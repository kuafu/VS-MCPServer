using System;
using System.Threading;
using System.Threading.Tasks;

namespace CodingWithCalvin.MCPServer.Services;

/// <summary>
/// Keeps the running server on the port a solution asks for. Decisions and the stop/start
/// sequence are serialized so two solution events cannot interleave. It never reacts to a
/// solution closing: agents close and reopen solutions over MCP and must not lose the server.
/// </summary>
internal sealed class SolutionPortCoordinator
{
    private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
    private readonly Func<int?> _getCurrentPort;
    private readonly Func<Task> _stopAsync;
    private Action<string> _log;

    /// <param name="getCurrentPort">Port the running server uses, or null when it is not running.</param>
    /// <param name="stopAsync">Stops the running server.</param>
    /// <param name="log">Writes a diagnostic line (e.g. to the output pane).</param>
    internal SolutionPortCoordinator(Func<int?> getCurrentPort, Func<Task> stopAsync, Action<string> log)
    {
        _getCurrentPort = getCurrentPort;
        _stopAsync = stopAsync;
        _log = log;
    }

    /// <summary>
    /// Ensures the server is running on <paramref name="desiredPort"/>: starts it when it is not
    /// running, restarts it when it runs on a different port, and does nothing otherwise.
    /// </summary>
    /// <param name="desiredPort">Port the current solution resolves to.</param>
    /// <param name="startAsync">Starts the server on <paramref name="desiredPort"/>.</param>
    /// <param name="reason">Short description of what triggered this, for the log.</param>
    /// <returns>True when a start or restart was performed.</returns>
    internal async Task<bool> EnsurePortAsync(int desiredPort, Func<Task> startAsync, string reason, Action<string>? log = null)
    {
        // The caller passes the output pane it captured for this call; the one captured at construction may be stale
        if (log != null)
        {
            _log = log;
        }

        _log($"[Port] {reason}: want port {desiredPort}, waiting for the port lock.");
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var currentPort = _getCurrentPort();
            _log($"[Port] {reason}: lock acquired, server port is {(currentPort.HasValue ? currentPort.Value.ToString() : "none")}.");

            if (currentPort == null)
            {
                _log($"[Port] {reason}: server not running, starting on port {desiredPort}.");
                await startAsync().ConfigureAwait(false);
                return true;
            }

            if (currentPort.Value == desiredPort)
            {
                return false;
            }

            _log($"[Port] {reason}: restarting server, port {currentPort.Value} -> {desiredPort}.");
            await _stopAsync().ConfigureAwait(false);
            await startAsync().ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }
}
