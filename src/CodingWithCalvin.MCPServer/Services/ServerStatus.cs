using System;
using System.Collections.Generic;
using CodingWithCalvin.MCPServer.Shared.Models;

namespace CodingWithCalvin.MCPServer.Services;

internal enum ServerHealth
{
    Stopped,
    Starting,
    Running,

    /// <summary>The server process exists but does not answer or does not listen.</summary>
    NotResponding
}

/// <summary>
/// Facts about this Visual Studio instance and its server, collected at one moment.
/// </summary>
internal sealed class ServerStatusSnapshot
{
    public bool IsProcessRunning { get; set; }

    public DateTime? StartedAtUtc { get; set; }

    /// <summary>The port the running server was started on.</summary>
    public int? RunningPort { get; set; }

    /// <summary>The port the open solution asks for, which a restart would use.</summary>
    public int SolutionPort { get; set; }

    /// <summary>The override file that <see cref="SolutionPort"/> comes from, or null for the global setting.</summary>
    public string? OverrideFile { get; set; }

    public bool IsOverrideFileInvalid { get; set; }

    /// <summary>Whether something listens on <see cref="SolutionPort"/>. Only read while the server is stopped.</summary>
    public bool IsPortTaken { get; set; }

    /// <summary>The server's own report, or null when it did not answer.</summary>
    public ServerActivity? Activity { get; set; }

    public string? SolutionPath { get; set; }

    public int VisualStudioProcessId { get; set; }

    public string ExtensionVersion { get; set; } = string.Empty;
}

internal sealed class ServerStatusRow
{
    public ServerStatusRow(string label, string value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public string Value { get; }
}

internal sealed class ServerStatusView
{
    public ServerStatusView(ServerHealth health, string headline, string? hint, IReadOnlyList<ServerStatusRow> rows)
    {
        Health = health;
        Headline = headline;
        Hint = hint;
        Rows = rows;
    }

    public ServerHealth Health { get; }

    public string Headline { get; }

    /// <summary>What is wrong and what to do about it, or null when nothing needs attention.</summary>
    public string? Hint { get; }

    public IReadOnlyList<ServerStatusRow> Rows { get; }
}

/// <summary>
/// Turns the collected facts into the text of the status window and its menu item.
/// </summary>
internal static class ServerStatusText
{
    /// <summary>How long a launched server may take to start listening before it counts as stuck.</summary>
    internal static readonly TimeSpan StartupGrace = TimeSpan.FromSeconds(10);

    internal static string Url(int port) => $"http://localhost:{port}/sse";

    internal static ServerHealth GetHealth(bool isProcessRunning, bool isServing, DateTime? startedAtUtc, DateTime utcNow)
    {
        if (!isProcessRunning)
        {
            return ServerHealth.Stopped;
        }

        if (isServing)
        {
            return ServerHealth.Running;
        }

        return startedAtUtc != null && utcNow - startedAtUtc.Value < StartupGrace
            ? ServerHealth.Starting
            : ServerHealth.NotResponding;
    }

    internal static string MenuText(ServerHealth health, int? port) =>
        health == ServerHealth.Stopped || port == null
            ? $"MCP 状态：{HealthText(health)}"
            : $"MCP 状态：{port} {HealthText(health)}";

    internal static ServerStatusView Describe(ServerStatusSnapshot status, DateTime utcNow)
    {
        var port = status.RunningPort ?? status.SolutionPort;
        var health = GetHealth(
            status.IsProcessRunning, status.Activity?.IsListening == true, status.StartedAtUtc, utcNow);

        var rows = new List<ServerStatusRow>
        {
            new ServerStatusRow("地址", Url(port)),
            new ServerStatusRow("端口来源", PortSource(status)),
            new ServerStatusRow("最近调用", status.IsProcessRunning ? LastCall(status.Activity, utcNow) : "服务未运行"),
            new ServerStatusRow("方案", string.IsNullOrEmpty(status.SolutionPath) ? "没有打开方案" : status.SolutionPath!),
            new ServerStatusRow("VS 进程号", status.VisualStudioProcessId.ToString()),
            new ServerStatusRow("扩展版本", status.ExtensionVersion)
        };

        return new ServerStatusView(health, $"{HealthText(health)} · 端口 {port}", Hint(status, health), rows);
    }

    private static string HealthText(ServerHealth health) => health switch
    {
        ServerHealth.Running => "运行中",
        ServerHealth.Starting => "正在启动",
        ServerHealth.NotResponding => "没有响应",
        _ => "已停止"
    };

    private static string? Hint(ServerStatusSnapshot status, ServerHealth health)
    {
        if (health == ServerHealth.NotResponding)
        {
            return "服务进程还在，但没有响应。点“重启”恢复。";
        }

        if (health == ServerHealth.Stopped)
        {
            return status.IsPortTaken
                ? $"端口 {status.SolutionPort} 已被其他程序占用，现在启动会失败。"
                : null;
        }

        return status.RunningPort != null && status.RunningPort != status.SolutionPort
            ? $"当前方案应使用端口 {status.SolutionPort}，点“重启”后生效。"
            : null;
    }

    private static string PortSource(ServerStatusSnapshot status)
    {
        if (status.IsOverrideFileInvalid)
        {
            return $"全局设置（工程配置无效，已忽略：{status.OverrideFile}）";
        }

        return status.OverrideFile == null ? "全局设置" : $"工程配置 {status.OverrideFile}";
    }

    private static string LastCall(ServerActivity? activity, DateTime utcNow)
    {
        if (activity == null)
        {
            return "未知";
        }

        if (activity.RunningTool != null && activity.RunningSinceUtc != null)
        {
            var others = activity.RunningCalls > 1 ? $"，另有 {activity.RunningCalls - 1} 个" : string.Empty;
            return $"正在执行 {activity.RunningTool}（已 {Duration(utcNow - activity.RunningSinceUtc.Value)}{others}）";
        }

        if (activity.LastTool != null && activity.LastCallAtUtc != null)
        {
            return $"{activity.LastTool}，{Duration(utcNow - activity.LastCallAtUtc.Value)}前";
        }

        return "服务启动后还没有调用";
    }

    private static string Duration(TimeSpan elapsed)
    {
        if (elapsed.TotalSeconds < 60)
        {
            return $"{Math.Max(0, (int)elapsed.TotalSeconds)} 秒";
        }

        return elapsed.TotalMinutes < 60
            ? $"{(int)elapsed.TotalMinutes} 分钟"
            : $"{(int)elapsed.TotalHours} 小时 {elapsed.Minutes} 分钟";
    }
}
