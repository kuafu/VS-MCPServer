using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using CodingWithCalvin.Otel4Vsix;
using CodingWithCalvin.MCPServer.Commands;
using CodingWithCalvin.MCPServer.Dialogs;
using CodingWithCalvin.MCPServer.Services;
using CodingWithCalvin.MCPServer.ToolWindows;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.ComponentModelHost;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CodingWithCalvin.MCPServer;

[PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
[InstalledProductRegistration(VsixInfo.DisplayName, VsixInfo.Description, VsixInfo.Version)]
[ProvideOptionPage(
    typeof(SettingsDialogPage),
    "MCP Server",
    "General",
    101,
    111,
    true,
    new string[0],
    ProvidesLocalizedCategoryName = false
)]
[ProvideAutoLoad(VSConstants.UICONTEXT.ShellInitialized_string, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideAutoLoad(VSConstants.UICONTEXT.NoSolution_string, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideAutoLoad(VSConstants.UICONTEXT.SolutionExists_string, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideAutoLoad(VSConstants.UICONTEXT.EmptySolution_string, PackageAutoLoadFlags.BackgroundLoad)]
[ProvideMenuResource("Menus.ctmenu", 1)]
[ProvideToolWindow(typeof(ServerStatusWindow), Style = VsDockStyle.Tabbed, Window = EnvDTE.Constants.vsWindowKindOutput)]
[Guid(VSCommandTableVsct.guidMCPServerPackageString)]
public sealed class MCPServerPackage : AsyncPackage
{
    public static MCPServerPackage? Instance { get; private set; }
    public static IServerProcessManager? ServerManager { get; private set; }
    public static IRpcServer? RpcServer { get; private set; }
    public static IVisualStudioService? VsService { get; private set; }
    internal static DebuggerPerformanceCounterService? DebuggerPerformanceCounters { get; private set; }
    public static IOutputPaneService? OutputPaneService { get; private set; }
    public static SettingsDialogPage? Settings { get; private set; }

    private IComponentModel? _componentModel;
    private SolutionPortCoordinator? _portCoordinator;
    private IVsSolution? _solution;
    private uint _solutionEventsCookie;

    protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
    {
        await base.InitializeAsync(cancellationToken, progress);
        await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

        Instance = this;
        Settings = (SettingsDialogPage)GetDialogPage(typeof(SettingsDialogPage));

        // Get MEF component model
        _componentModel = await GetServiceAsync(typeof(SComponentModel)) as IComponentModel;

        // Initialize telemetry
        var builder = VsixTelemetry.Configure()
            .WithServiceName(VsixInfo.DisplayName)
            .WithServiceVersion(VsixInfo.Version)
            .WithVisualStudioAttributes(this)
            .WithEnvironmentAttributes();

#if !DEBUG
        // Builds without an injected key (forks, local builds) send no telemetry
        // string.Equals keeps the const key from being folded into unreachable code (CS0162)
        if (!string.Equals(HoneycombConfig.ApiKey, "PLACEHOLDER", StringComparison.Ordinal))
        {
            builder
                .WithOtlpHttp("https://api.honeycomb.io")
                .WithHeader("x-honeycomb-team", HoneycombConfig.ApiKey);
        }
#endif

        builder.Initialize();

        await ServerCommands.InitializeAsync(this);

        // Re-evaluate the port whenever a solution finishes opening. Closing a solution is
        // deliberately not handled: agents close and reopen solutions over MCP.
        // IVsSolutionEvents is raised on the UI thread for every open, including automation.
        _solution = await GetServiceAsync(typeof(SVsSolution)) as IVsSolution;
        if (_solution != null)
        {
            _solution.AdviseSolutionEvents(new SolutionOpenedListener(() => ApplySolutionPort("solution opened")), out _solutionEventsCookie);
        }

        // Auto-start server if configured. If a solution is already open, its port wins.
        ApplySolutionPort("package initialized");
    }

    /// <summary>
    /// Starts or restarts the server on the port the current solution resolves to. Only acts
    /// when auto-start is enabled; manually started servers are left alone.
    /// </summary>
    private void ApplySolutionPort(string reason)
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        if (Settings == null || !Settings.AutoStart)
        {
            return;
        }

        InitializeServices();
        var serverManager = ServerManager;
        if (serverManager == null)
        {
            return;
        }

        // Capture settings on UI thread (including output pane and port), then run on background
        var startSettings = ServerCommands.CaptureSettings();
        var pane = startSettings.OutputPane;
        var port = startSettings.Port;

        _portCoordinator ??= new SolutionPortCoordinator(
            () => serverManager.CurrentPort,
            () => serverManager.StopAsync(),
            message => WriteToPane(pane, message));

        var coordinator = _portCoordinator;

        _ = Task.Run(async () =>
        {
            try
            {
                await coordinator.EnsurePortAsync(port, () => serverManager.StartAsync(startSettings), reason, message => WriteToPane(pane, message));
            }
            catch (Exception ex)
            {
                // Fire-and-forget boundary: surface the failure instead of leaving it unobserved.
                WriteToPane(pane, $"[Port] Failed to apply port {port} ({reason}): {ex.Message}");
                VsixTelemetry.TrackException(ex);
            }
        });
    }

    internal void ShowStatusWindow()
    {
        _ = JoinableTaskFactory.RunAsync(
            () => ShowToolWindowAsync(typeof(ServerStatusWindow), 0, create: true, DisposalToken));
    }

    public override IVsAsyncToolWindowFactory? GetAsyncToolWindowFactory(Guid toolWindowType) =>
        toolWindowType == typeof(ServerStatusWindow).GUID ? this : null;

    protected override string GetToolWindowTitle(Type toolWindowType, int id) =>
        toolWindowType == typeof(ServerStatusWindow)
            ? ServerStatusWindow.Title
            : base.GetToolWindowTitle(toolWindowType, id);

    private static void WriteToPane(IVsOutputWindowPane? pane, string message)
    {
        try
        {
            pane?.OutputStringThreadSafe($"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MCPServer: error writing to output pane: {ex}");
        }
    }

    internal static int GlobalPort => Settings?.Port ?? 5050;

    /// <summary>
    /// Full path of the open solution, or null or empty when there is none.
    /// </summary>
    internal static string? GetSolutionFullName()
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        var dte = Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE;
        return dte?.Solution?.FullName;
    }

    /// <summary>
    /// Port for the current solution: the <c>.vs/vs-mcp.json</c> override when valid, otherwise
    /// the global setting. Must be called on the UI thread because it reads the DTE.
    /// </summary>
    internal static int ResolveEffectivePort()
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        var globalPort = GlobalPort;
        var solutionFullName = GetSolutionFullName();

        if (string.IsNullOrEmpty(solutionFullName))
        {
            return globalPort;
        }

        var pane = OutputPaneService?.GetPane();
        var port = SolutionPortResolver.ResolvePortFromDisk(
            solutionFullName,
            globalPort,
            message => WriteToPane(pane, $"[Port] {message}"));

        var source = port == globalPort
            ? "global setting"
            : $"override file {SolutionPortResolver.OverrideFilePath(solutionFullName)}";
        WriteToPane(pane, $"[Port] Using port {port} for solution '{solutionFullName}' ({source}).");

        return port;
    }

    public void InitializeServices()
    {
        if (VsService == null && _componentModel != null)
        {
            VsService = _componentModel.GetService<IVisualStudioService>();
            RpcServer = _componentModel.GetService<IRpcServer>();
            ServerManager = _componentModel.GetService<IServerProcessManager>();
            OutputPaneService = _componentModel.GetService<IOutputPaneService>();
        }

        if (VsService != null && DebuggerPerformanceCounters == null)
        {
            try
            {
                var performanceCounters = new DebuggerPerformanceCounterService(this);
                performanceCounters.Initialize();
                DebuggerPerformanceCounters = performanceCounters;
            }
            catch (Exception ex)
            {
                VsixTelemetry.TrackException(ex);
            }
        }
    }

    /// <summary>
    /// Total time package disposal will spend shutting the server down before giving up and
    /// letting Visual Studio finish exiting.
    /// </summary>
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    /// <remarks>
    /// Visual Studio calls this on the UI thread. Shutdown work is therefore pushed onto the
    /// thread pool and waited on with a timeout: <see cref="Task.Run(Func{Task})"/> starts with
    /// no synchronization context, so no continuation can need the UI thread back, and the
    /// timeout bounds the damage if one ever does. Blocking the UI thread directly on
    /// <c>StopAsync</c> deadlocked and left devenv.exe resident after the main window closed
    /// (issue #97).
    /// </remarks>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try
            {
                DebuggerPerformanceCounters?.Dispose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"MCPServer: error disposing debugger performance counters: {ex}");
            }
            DebuggerPerformanceCounters = null;

            if (_solution != null && _solutionEventsCookie != 0)
            {
                _solution.UnadviseSolutionEvents(_solutionEventsCookie);
                _solutionEventsCookie = 0;
            }

            var serverManager = ServerManager;

            if (serverManager != null)
            {
                try
                {
                    var stopTask = Task.Run(() => serverManager.StopAsync());

                    // VSTHRD002: Dispose cannot be async, so a blocking wait is unavoidable. It is
                    // safe here because Task.Run starts the work without a synchronization context
                    // and StopAsync uses ConfigureAwait(false) throughout, so no continuation can
                    // require this thread. The timeout guarantees VS exits regardless.
#pragma warning disable VSTHRD002
                    if (!stopTask.Wait(ShutdownTimeout))
#pragma warning restore VSTHRD002
                    {
                        // The job object assigned at start-up still guarantees the server
                        // process dies when devenv.exe does, so exiting is safe here.
                        System.Diagnostics.Debug.WriteLine("MCPServer: server shutdown timed out during package disposal.");
                    }
                }
                catch (Exception ex)
                {
                    // A failure to stop the server must never prevent Visual Studio from exiting.
                    System.Diagnostics.Debug.WriteLine($"MCPServer: error stopping server during package disposal: {ex}");
                }
            }

            try
            {
                RpcServer?.Dispose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"MCPServer: error disposing RPC server: {ex}");
            }

            try
            {
                (VsService as IDisposable)?.Dispose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"MCPServer: error disposing Visual Studio services: {ex}");
            }

            VsixTelemetry.Shutdown();

            ServerManager = null;
            RpcServer = null;
            VsService = null;
            OutputPaneService = null;
            Settings = null;
            Instance = null;
        }

        base.Dispose(disposing);
    }
}
