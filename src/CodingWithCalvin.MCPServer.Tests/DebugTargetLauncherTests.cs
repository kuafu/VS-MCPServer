using System;
using CodingWithCalvin.MCPServer.Services;
using Microsoft.VisualStudio.Shell.Interop;
using Xunit;

namespace CodingWithCalvin.MCPServer.Tests;

public class DebugTargetLauncherTests
{
    private const uint ProjectFlags = 0x80;
    private const uint Silent = (uint)__VSDBGLAUNCHFLAGS.DBGLAUNCH_Silent;
    private const uint NoDebug = (uint)__VSDBGLAUNCHFLAGS.DBGLAUNCH_NoDebug;

    [Fact]
    public void Launch_ReplacesOnlyTheArguments()
    {
        var debugger = new FakeDebugger();

        var result = DebugTargetLauncher.Launch(
            new FakeConfiguration(), debugger, noDebug: false, "\"C:\\My Game\\Game.uproject\" -log");

        var launched = Assert.Single(debugger.Launched);
        Assert.Equal("\"C:\\My Game\\Game.uproject\" -log", launched.bstrArg);
        Assert.Equal(FakeConfiguration.Executable, launched.bstrExe);
        Assert.Equal(FakeConfiguration.WorkingDirectory, launched.bstrCurDir);
        Assert.Equal(FakeConfiguration.Environment, launched.bstrEnv);
        Assert.Equal(FakeConfiguration.Engine, launched.guidLaunchDebugEngine);
        Assert.Equal(ProjectFlags | Silent, launched.LaunchFlags);

        Assert.True(result.Started);
        Assert.Null(result.Message);
        Assert.Equal(FakeDebugger.ProcessId, result.ProcessId);
        Assert.Equal("\"C:\\Engine\\Editor.exe\" \"C:\\My Game\\Game.uproject\" -log", result.CommandLine);
        Assert.Equal(FakeConfiguration.WorkingDirectory, result.WorkingDirectory);
    }

    [Fact]
    public void Launch_WithoutDebugging_QueriesAndLaunchesWithNoDebug()
    {
        var configuration = new FakeConfiguration();
        var debugger = new FakeDebugger();

        DebugTargetLauncher.Launch(configuration, debugger, noDebug: true, "-log");

        Assert.Equal(NoDebug, configuration.QueriedFlags);
        Assert.Equal(ProjectFlags | Silent | NoDebug, Assert.Single(debugger.Launched).LaunchFlags);
    }

    [Fact]
    public void Launch_WithEmptyArguments_DropsTheConfiguredOnes()
    {
        var debugger = new FakeDebugger();

        var result = DebugTargetLauncher.Launch(new FakeConfiguration(), debugger, noDebug: false, string.Empty);

        Assert.Equal(string.Empty, Assert.Single(debugger.Launched).bstrArg);
        Assert.Equal("\"C:\\Engine\\Editor.exe\"", result.CommandLine);
    }

    [Fact]
    public void Launch_ProjectWithoutLaunchTarget_ExplainsWhyAndLaunchesNothing()
    {
        var debugger = new FakeDebugger();

        var result = DebugTargetLauncher.Launch(new object(), debugger, noDebug: false, "-log");

        Assert.False(result.Started);
        Assert.Contains("does not expose its launch target", result.Message);
        Assert.Empty(debugger.Launched);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Launch_WithoutExactlyOneTarget_LaunchesNothing(uint targetCount)
    {
        var debugger = new FakeDebugger();

        var result = DebugTargetLauncher.Launch(
            new FakeConfiguration { TargetCount = targetCount }, debugger, noDebug: false, "-log");

        Assert.False(result.Started);
        Assert.Contains($"{targetCount} launch targets", result.Message);
        Assert.Empty(debugger.Launched);
    }

    private sealed class FakeConfiguration : IVsQueryDebuggableProjectCfg2
    {
        public const string Executable = "C:\\Engine\\Editor.exe";
        public const string WorkingDirectory = "C:\\Project";
        public const string Environment = "A=1\0";
        public static readonly Guid Engine = new Guid("3b476d35-a401-11d2-aad4-00c04f990171");

        public uint TargetCount { get; set; } = 1;

        public uint QueriedFlags { get; private set; }

        public void QueryDebugTargets(
            uint grfLaunch, uint cTargets, VsDebugTargetInfo4[]? rgDebugTargetInfo, uint[]? pcActual)
        {
            QueriedFlags = grfLaunch;
            pcActual![0] = TargetCount;
            if (cTargets == 0)
            {
                return;
            }

            rgDebugTargetInfo![0].bstrExe = Executable;
            rgDebugTargetInfo[0].bstrArg = "-configured";
            rgDebugTargetInfo[0].bstrCurDir = WorkingDirectory;
            rgDebugTargetInfo[0].bstrEnv = Environment;
            rgDebugTargetInfo[0].guidLaunchDebugEngine = Engine;
            rgDebugTargetInfo[0].LaunchFlags = ProjectFlags;
        }
    }

    private sealed class FakeDebugger : IVsDebugger4
    {
        public const int ProcessId = 4242;

        public VsDebugTargetInfo4[] Launched { get; private set; } = Array.Empty<VsDebugTargetInfo4>();

        public void LaunchDebugTargets4(
            uint cTargets, VsDebugTargetInfo4[] rgDebugTargetInfo, VsDebugTargetProcessInfo[] pLaunchResults)
        {
            Launched = rgDebugTargetInfo;
            pLaunchResults[0].dwProcessId = ProcessId;
        }

        public void EnumCurrentlyDebuggingProjects(out IEnumHierarchies ppDebuggingProjects) =>
            throw new NotSupportedException();
    }
}
