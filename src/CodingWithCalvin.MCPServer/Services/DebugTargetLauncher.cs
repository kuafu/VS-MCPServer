using CodingWithCalvin.MCPServer.Shared.Models;
using Microsoft.VisualStudio.Shell.Interop;

namespace CodingWithCalvin.MCPServer.Services;

/// <summary>
/// Launches a project's own F5 target with different arguments, without touching the project's settings.
/// </summary>
internal static class DebugTargetLauncher
{
    internal static LaunchProjectResult Launch(object? configuration, IVsDebugger4 debugger, bool noDebug, string arguments)
    {
        if (configuration is not IVsQueryDebuggableProjectCfg2 queryable)
        {
            return new LaunchProjectResult
            {
                Message = "The startup project does not expose its launch target, so its arguments cannot be replaced. "
                    + "Launch it without arguments, or choose a C++ project."
            };
        }

        var launchFlags = noDebug ? (uint)__VSDBGLAUNCHFLAGS.DBGLAUNCH_NoDebug : 0;
        var count = new uint[1];
        queryable.QueryDebugTargets(launchFlags, 0, null, count);
        if (count[0] != 1)
        {
            return new LaunchProjectResult
            {
                Message = $"The startup project has {count[0]} launch targets; launching with arguments needs exactly one."
            };
        }

        // The project fills in the executable, working directory, environment and debug engine it
        // would use for F5, with its macros already expanded.
        var targets = new VsDebugTargetInfo4[1];
        queryable.QueryDebugTargets(launchFlags, 1, targets, count);
        targets[0].bstrArg = arguments;

        // Silent makes a failed launch throw with the reason instead of blocking on a message box.
        targets[0].LaunchFlags |= launchFlags | (uint)__VSDBGLAUNCHFLAGS.DBGLAUNCH_Silent;

        var processes = new VsDebugTargetProcessInfo[1];
        debugger.LaunchDebugTargets4(1, targets, processes);

        return new LaunchProjectResult
        {
            Started = true,
            ProcessId = (int)processes[0].dwProcessId,
            CommandLine = $"\"{targets[0].bstrExe}\" {arguments}".TrimEnd(),
            WorkingDirectory = targets[0].bstrCurDir
        };
    }
}
