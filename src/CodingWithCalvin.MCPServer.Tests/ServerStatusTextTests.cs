using System;
using System.Linq;
using CodingWithCalvin.MCPServer.Services;
using CodingWithCalvin.MCPServer.Shared.Models;
using Xunit;

namespace CodingWithCalvin.MCPServer.Tests;

public class ServerStatusTextTests
{
    private static readonly DateTime Now = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Describe_RunningServer_ShowsItsPortWithoutAHint()
    {
        var view = ServerStatusText.Describe(Running(), Now);

        Assert.Equal(ServerHealth.Running, view.Health);
        Assert.Equal("运行中 · 端口 5051", view.Headline);
        Assert.Null(view.Hint);
        Assert.Equal("http://localhost:5051/sse", Row(view, "地址"));
        Assert.Equal(@"工程配置 C:\Game\.vs\vs-mcp.json", Row(view, "端口来源"));
        Assert.Equal(@"C:\Game\Game.sln", Row(view, "方案"));
        Assert.Equal("4242", Row(view, "VS 进程号"));
        Assert.Equal("1.2.3", Row(view, "扩展版本"));
    }

    [Fact]
    public void Describe_StoppedServer_WarnsWhenThePortIsTaken()
    {
        var status = Running();
        status.IsProcessRunning = false;
        status.RunningPort = null;
        status.Activity = null;

        var free = ServerStatusText.Describe(status, Now);
        Assert.Equal(ServerHealth.Stopped, free.Health);
        Assert.Equal("已停止 · 端口 5051", free.Headline);
        Assert.Equal("服务未运行", Row(free, "最近调用"));
        Assert.Null(free.Hint);

        status.IsPortTaken = true;
        Assert.Contains("5051 已被其他程序占用", ServerStatusText.Describe(status, Now).Hint);
    }

    [Fact]
    public void Describe_PortChangedWhileRunning_KeepsTheRealPortAndSuggestsARestart()
    {
        var status = Running();
        status.SolutionPort = 5052;

        var view = ServerStatusText.Describe(status, Now);

        Assert.Equal("运行中 · 端口 5051", view.Headline);
        Assert.Equal("http://localhost:5051/sse", Row(view, "地址"));
        Assert.Contains("应使用端口 5052", view.Hint);
    }

    [Theory]
    [InlineData(3, "正在启动 · 端口 5051")]
    [InlineData(60, "没有响应 · 端口 5051")]
    public void Describe_ServerThatDoesNotAnswer_IsStuckOnlyAfterTheStartupGrace(int secondsSinceStart, string headline)
    {
        var status = Running();
        status.StartedAtUtc = Now.AddSeconds(-secondsSinceStart);
        status.Activity = null;

        Assert.Equal(headline, ServerStatusText.Describe(status, Now).Headline);
    }

    [Fact]
    public void Describe_ServerThatAnswersButDoesNotListen_IsNotRunning()
    {
        var status = Running();
        status.Activity!.IsListening = false;

        var view = ServerStatusText.Describe(status, Now);

        Assert.Equal(ServerHealth.NotResponding, view.Health);
        Assert.Contains("重启", view.Hint);
    }

    [Fact]
    public void Describe_PortSource_NamesTheGlobalSettingAndAnInvalidOverride()
    {
        var status = Running();
        status.IsOverrideFileInvalid = true;
        Assert.Contains("工程配置无效", Row(ServerStatusText.Describe(status, Now), "端口来源"));

        status.IsOverrideFileInvalid = false;
        status.OverrideFile = null;
        Assert.Equal("全局设置", Row(ServerStatusText.Describe(status, Now), "端口来源"));
    }

    [Fact]
    public void Describe_NoSolution_SaysSo()
    {
        var status = Running();
        status.SolutionPath = string.Empty;

        Assert.Equal("没有打开方案", Row(ServerStatusText.Describe(status, Now), "方案"));
    }

    [Fact]
    public void Describe_LastCall_CoversIdleRunningAndNeverCalled()
    {
        var status = Running();
        Assert.Equal("服务启动后还没有调用", Row(ServerStatusText.Describe(status, Now), "最近调用"));

        status.Activity!.LastTool = "solution_info";
        status.Activity.LastCallAtUtc = Now.AddMinutes(-3);
        Assert.Equal("solution_info，3 分钟前", Row(ServerStatusText.Describe(status, Now), "最近调用"));

        status.Activity.RunningCalls = 2;
        status.Activity.RunningTool = "build_solution";
        status.Activity.RunningSinceUtc = Now.AddSeconds(-12);
        Assert.Equal(
            "正在执行 build_solution（已 12 秒，另有 1 个）", Row(ServerStatusText.Describe(status, Now), "最近调用"));

        status.Activity = null;
        Assert.Equal("未知", Row(ServerStatusText.Describe(status, Now), "最近调用"));
    }

    [Fact]
    public void MenuText_ShowsPortAndState()
    {
        Assert.Equal("MCP 状态：5051 运行中", ServerStatusText.MenuText(ServerHealth.Running, 5051));
        Assert.Equal("MCP 状态：5051 没有响应", ServerStatusText.MenuText(ServerHealth.NotResponding, 5051));
        Assert.Equal("MCP 状态：正在启动", ServerStatusText.MenuText(ServerHealth.Starting, null));
        Assert.Equal("MCP 状态：已停止", ServerStatusText.MenuText(ServerHealth.Stopped, null));
    }

    private static string Row(ServerStatusView view, string label) => view.Rows.Single(row => row.Label == label).Value;

    private static ServerStatusSnapshot Running() => new ServerStatusSnapshot
    {
        IsProcessRunning = true,
        StartedAtUtc = Now.AddHours(-1),
        RunningPort = 5051,
        SolutionPort = 5051,
        OverrideFile = @"C:\Game\.vs\vs-mcp.json",
        SolutionPath = @"C:\Game\Game.sln",
        VisualStudioProcessId = 4242,
        ExtensionVersion = "1.2.3",
        Activity = new ServerActivity { IsListening = true }
    };
}
