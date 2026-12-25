using System;

namespace CodingWithCalvin.MCPServer.Shared.Models;

/// <summary>
/// What the MCP server process reports about itself. Answering at all proves it is alive.
/// </summary>
public class ServerActivity
{
    /// <summary>
    /// True once the HTTP endpoint is bound; the process exists for a moment before that.
    /// </summary>
    public bool IsListening { get; set; }

    /// <summary>
    /// Number of tool calls that have started and not returned yet.
    /// </summary>
    public int RunningCalls { get; set; }

    /// <summary>
    /// The tool that has been running longest. Null when nothing is running.
    /// </summary>
    public string? RunningTool { get; set; }

    public DateTime? RunningSinceUtc { get; set; }

    /// <summary>
    /// The most recently started tool call, finished or not. Null when no tool was called yet.
    /// </summary>
    public string? LastTool { get; set; }

    public DateTime? LastCallAtUtc { get; set; }
}
