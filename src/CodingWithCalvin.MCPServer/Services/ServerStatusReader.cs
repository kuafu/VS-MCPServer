using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using CodingWithCalvin.MCPServer.Shared.Models;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CodingWithCalvin.MCPServer.Services;

/// <summary>
/// Collects the facts the status window shows. Reads only; never starts or stops anything.
/// </summary>
internal static class ServerStatusReader
{
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(2);

    internal static async Task<ServerStatusSnapshot> ReadAsync()
    {
        await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

        var serverManager = MCPServerPackage.ServerManager;
        var solutionPath = MCPServerPackage.GetSolutionFullName();

        // Unlike ResolveEffectivePort this must not write to the output pane: it runs every few seconds.
        string? warning = null;
        var solutionPort = SolutionPortResolver.ResolvePortFromDisk(
            solutionPath, MCPServerPackage.GlobalPort, message => warning = message);
        var overrideFile = SolutionPortResolver.OverrideFilePath(solutionPath);

        var status = new ServerStatusSnapshot
        {
            IsProcessRunning = serverManager?.IsRunning == true,
            StartedAtUtc = serverManager?.StartedAtUtc,
            RunningPort = serverManager?.CurrentPort,
            SolutionPort = solutionPort,
            OverrideFile = overrideFile != null && File.Exists(overrideFile) ? overrideFile : null,
            IsOverrideFileInvalid = warning != null,
            SolutionPath = solutionPath,
            VisualStudioProcessId = Process.GetCurrentProcess().Id,
            ExtensionVersion = VsixInfo.Version
        };

        if (status.IsProcessRunning)
        {
            status.Activity = await QueryActivityAsync();
        }
        else
        {
            status.IsPortTaken = IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners()
                .Any(endpoint => endpoint.Port == solutionPort);
        }

        return status;
    }

    private static async Task<ServerActivity?> QueryActivityAsync()
    {
        var rpcServer = MCPServerPackage.RpcServer;
        if (rpcServer == null)
        {
            return null;
        }

        try
        {
            var query = rpcServer.GetServerActivityAsync();
            var finished = await Task.WhenAny(query, Task.Delay(QueryTimeout));
            return finished == query ? await query : null;
        }
        catch (Exception)
        {
            // A broken pipe means the same as no answer: the server is not usable right now.
            return null;
        }
    }
}
