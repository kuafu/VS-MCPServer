using System;
using CodingWithCalvin.MCPServer.Shared;
using Xunit;

namespace CodingWithCalvin.MCPServer.Tests;

public class ToolActivityTrackerTests
{
    private DateTime _now = new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Snapshot_BeforeAnyCall_ReportsNothing()
    {
        var activity = new ToolActivityTracker().Snapshot();

        Assert.False(activity.IsListening);
        Assert.Equal(0, activity.RunningCalls);
        Assert.Null(activity.RunningTool);
        Assert.Null(activity.LastTool);
        Assert.Null(activity.LastCallAtUtc);
    }

    [Fact]
    public void Snapshot_WithOverlappingCalls_ReportsTheLongestRunningAndTheLastStarted()
    {
        var tracker = new ToolActivityTracker(() => _now);
        var started = _now;
        tracker.SetListening(true);

        using var build = tracker.Begin("build_solution");
        _now = _now.AddSeconds(5);
        var status = tracker.Begin("build_status");

        var overlapping = tracker.Snapshot();
        Assert.True(overlapping.IsListening);
        Assert.Equal(2, overlapping.RunningCalls);
        Assert.Equal("build_solution", overlapping.RunningTool);
        Assert.Equal(started, overlapping.RunningSinceUtc);
        Assert.Equal("build_status", overlapping.LastTool);

        status.Dispose();

        var afterwards = tracker.Snapshot();
        Assert.Equal(1, afterwards.RunningCalls);
        Assert.Equal("build_solution", afterwards.RunningTool);
        Assert.Equal("build_status", afterwards.LastTool);
        Assert.Equal(started.AddSeconds(5), afterwards.LastCallAtUtc);
    }

    [Fact]
    public void Begin_DisposedTwice_EndsOnlyItsOwnCall()
    {
        var tracker = new ToolActivityTracker(() => _now);
        var first = tracker.Begin("solution_info");
        using var second = tracker.Begin("solution_info");

        first.Dispose();
        first.Dispose();

        Assert.Equal(1, tracker.Snapshot().RunningCalls);
    }
}
