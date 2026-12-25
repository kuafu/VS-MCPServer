using System;
using System.Collections.Generic;
using CodingWithCalvin.MCPServer.Shared.Models;

namespace CodingWithCalvin.MCPServer.Shared;

/// <summary>
/// Remembers which tool calls are running and which one came last. Thread-safe: calls overlap.
/// </summary>
public sealed class ToolActivityTracker
{
    private readonly object _gate = new object();
    private readonly List<Call> _running = new List<Call>();
    private readonly Func<DateTime> _utcNow;
    private bool _isListening;
    private string? _lastTool;
    private DateTime? _lastCallAtUtc;

    public ToolActivityTracker(Func<DateTime>? utcNow = null)
    {
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public void SetListening(bool isListening)
    {
        lock (_gate)
        {
            _isListening = isListening;
        }
    }

    /// <summary>
    /// Records the start of a tool call; dispose the result when the call returns.
    /// </summary>
    public IDisposable Begin(string toolName)
    {
        lock (_gate)
        {
            var call = new Call(this, toolName, _utcNow());
            _running.Add(call);
            _lastTool = toolName;
            _lastCallAtUtc = call.StartedAtUtc;
            return call;
        }
    }

    public ServerActivity Snapshot()
    {
        lock (_gate)
        {
            // Calls are appended as they start, so the first one has been running longest.
            var oldest = _running.Count > 0 ? _running[0] : null;

            return new ServerActivity
            {
                IsListening = _isListening,
                RunningCalls = _running.Count,
                RunningTool = oldest?.ToolName,
                RunningSinceUtc = oldest?.StartedAtUtc,
                LastTool = _lastTool,
                LastCallAtUtc = _lastCallAtUtc
            };
        }
    }

    private sealed class Call : IDisposable
    {
        private readonly ToolActivityTracker _owner;

        public Call(ToolActivityTracker owner, string toolName, DateTime startedAtUtc)
        {
            _owner = owner;
            ToolName = toolName;
            StartedAtUtc = startedAtUtc;
        }

        public string ToolName { get; }

        public DateTime StartedAtUtc { get; }

        public void Dispose()
        {
            lock (_owner._gate)
            {
                _owner._running.Remove(this);
            }
        }
    }
}
