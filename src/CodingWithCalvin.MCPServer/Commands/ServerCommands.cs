using System;
using System.ComponentModel.Design;
using System.Linq;
using System.Windows;
using CodingWithCalvin.MCPServer.Services;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace CodingWithCalvin.MCPServer.Commands;

internal sealed class ServerCommands
{
    public static async Task InitializeAsync(AsyncPackage package)
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

        var commandService = await package.GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
        if (commandService == null)
        {
            return;
        }

        // Start Server command
        var startCommandId = new CommandID(VSCommandTableVsct.guidMCPServerPackageCmdSet.Guid, VSCommandTableVsct.guidMCPServerPackageCmdSet.cmdidStartServer);
        var startCommand = new OleMenuCommand(OnStartServer, startCommandId);
        startCommand.BeforeQueryStatus += OnBeforeQueryStatusStart;
        commandService.AddCommand(startCommand);

        // Stop Server command
        var stopCommandId = new CommandID(VSCommandTableVsct.guidMCPServerPackageCmdSet.Guid, VSCommandTableVsct.guidMCPServerPackageCmdSet.cmdidStopServer);
        var stopCommand = new OleMenuCommand(OnStopServer, stopCommandId);
        stopCommand.BeforeQueryStatus += OnBeforeQueryStatusStop;
        commandService.AddCommand(stopCommand);

        // Restart Server command
        var restartCommandId = new CommandID(VSCommandTableVsct.guidMCPServerPackageCmdSet.Guid, VSCommandTableVsct.guidMCPServerPackageCmdSet.cmdidRestartServer);
        var restartCommand = new OleMenuCommand(OnRestartServer, restartCommandId);
        restartCommand.BeforeQueryStatus += OnBeforeQueryStatusStop;
        commandService.AddCommand(restartCommand);

        // Status window command; its text carries the port and state
        var showStatusCommandId = new CommandID(VSCommandTableVsct.guidMCPServerPackageCmdSet.Guid, VSCommandTableVsct.guidMCPServerPackageCmdSet.cmdidShowStatus);
        var showStatusCommand = new OleMenuCommand(OnShowStatus, showStatusCommandId);
        showStatusCommand.BeforeQueryStatus += OnBeforeQueryStatusShowStatus;
        commandService.AddCommand(showStatusCommand);

        // Copy Server URL command
        var copyUrlCommandId = new CommandID(VSCommandTableVsct.guidMCPServerPackageCmdSet.Guid, VSCommandTableVsct.guidMCPServerPackageCmdSet.cmdidCopyServerUrl);
        var copyUrlCommand = new OleMenuCommand(OnCopyServerUrl, copyUrlCommandId);
        commandService.AddCommand(copyUrlCommand);

        // Show Available Tools command
        var showToolsCommandId = new CommandID(VSCommandTableVsct.guidMCPServerPackageCmdSet.Guid, VSCommandTableVsct.guidMCPServerPackageCmdSet.cmdidShowTools);
        var showToolsCommand = new OleMenuCommand(OnShowTools, showToolsCommandId);
        showToolsCommand.BeforeQueryStatus += OnBeforeQueryStatusStop;
        commandService.AddCommand(showToolsCommand);
    }

    private static void EnsureServicesInitialized()
    {
        MCPServerPackage.Instance?.InitializeServices();
    }

    private static void OnBeforeQueryStatusStart(object sender, EventArgs e)
    {
        if (sender is OleMenuCommand command)
        {
            command.Enabled = MCPServerPackage.ServerManager == null || !MCPServerPackage.ServerManager.IsRunning;
        }
    }

    private static void OnBeforeQueryStatusStop(object sender, EventArgs e)
    {
        if (sender is OleMenuCommand command)
        {
            command.Enabled = MCPServerPackage.ServerManager != null && MCPServerPackage.ServerManager.IsRunning;
        }
    }

    private static void OnBeforeQueryStatusShowStatus(object sender, EventArgs e)
    {
        if (sender is OleMenuCommand command)
        {
            var serverManager = MCPServerPackage.ServerManager;

            // The menu cannot wait for the server to answer, so an open connection has to do here.
            var health = ServerStatusText.GetHealth(
                serverManager?.IsRunning == true,
                MCPServerPackage.RpcServer?.IsConnected == true,
                serverManager?.StartedAtUtc,
                DateTime.UtcNow);
            command.Text = ServerStatusText.MenuText(health, serverManager?.CurrentPort);
        }
    }

    private static void OnShowStatus(object sender, EventArgs e)
    {
        MCPServerPackage.Instance?.ShowStatusWindow();
    }

    internal static ServerStartSettings CaptureSettings()
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        var settings = MCPServerPackage.Settings;

        return new ServerStartSettings
        {
            BindingAddress = settings?.BindingAddress ?? "localhost",
            Port = MCPServerPackage.ResolveEffectivePort(),
            ServerName = settings?.ServerName ?? "Visual Studio MCP",
            LogLevel = settings?.LogLevel.ToString() ?? "Information",
            LogRetentionDays = settings?.LogRetentionDays ?? 7,
            OutputPane = MCPServerPackage.OutputPaneService?.GetPane()
        };
    }

    internal static void OnStartServer(object sender, EventArgs e)
    {
        // Capture everything we need on UI thread before going to background
        EnsureServicesInitialized();
        var serverManager = MCPServerPackage.ServerManager;
        if (serverManager == null) return;

        var startSettings = CaptureSettings();

        _ = Task.Run(async () =>
        {
            await serverManager.StartAsync(startSettings);

            // Refresh command states on UI thread after server starts
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        });
    }

    internal static void OnStopServer(object sender, EventArgs e)
    {
        var serverManager = MCPServerPackage.ServerManager;
        if (serverManager == null) return;

        _ = Task.Run(async () =>
        {
            await serverManager.StopAsync();

            // Refresh command states on UI thread after server stops
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        });
    }

    internal static void OnRestartServer(object sender, EventArgs e)
    {
        var serverManager = MCPServerPackage.ServerManager;
        if (serverManager == null) return;

        var startSettings = CaptureSettings();

        _ = Task.Run(async () =>
        {
            await serverManager.StopAsync();
            await serverManager.StartAsync(startSettings);

            // Refresh command states on UI thread after server restarts
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        });
    }

    internal static void OnCopyServerUrl(object sender, EventArgs e)
    {
        ThreadHelper.ThrowIfNotOnUIThread();

        // A running server keeps its port until it restarts, even if the solution now asks for another.
        var port = MCPServerPackage.ServerManager?.CurrentPort ?? MCPServerPackage.ResolveEffectivePort();
        Clipboard.SetText(ServerStatusText.Url(port));
    }

    private static void OnShowTools(object sender, EventArgs e)
    {
        ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

            if (MCPServerPackage.Instance == null)
            {
                return;
            }

            if (MCPServerPackage.RpcServer == null || !MCPServerPackage.RpcServer.IsConnected)
            {
                VsShellUtilities.ShowMessageBox(
                    MCPServerPackage.Instance,
                    "Server is not connected. Start the server first.",
                    "VS MCP Server",
                    OLEMSGICON.OLEMSGICON_INFO,
                    OLEMSGBUTTON.OLEMSGBUTTON_OK,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
                return;
            }

            var tools = await MCPServerPackage.RpcServer.GetAvailableToolsAsync();
            var message = tools.Count == 0
                ? "No tools available."
                : string.Join("\n", tools.GroupBy(t => t.Category).OrderBy(g => g.Key)
                    .SelectMany(g => new[] { $"\n{g.Key.ToUpperInvariant()} TOOLS:" }
                        .Concat(g.OrderBy(t => t.Name).Select(t => $"  {t.Name}"))));

            VsShellUtilities.ShowMessageBox(
                MCPServerPackage.Instance,
                message,
                "VS MCP Server - Available Tools",
                OLEMSGICON.OLEMSGICON_INFO,
                OLEMSGBUTTON.OLEMSGBUTTON_OK,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        });
    }
}
