using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CodingWithCalvin.MCPServer.Services;
using Xunit;

namespace CodingWithCalvin.MCPServer.Tests;

public class SolutionPortResolverTests
{
    private const int GlobalPort = 5050;
    private static readonly string SolutionPath = Path.Combine(Path.GetTempPath(), "Proj", "Proj.sln");

    private static int Resolve(string? solution, string? fileContent, List<string>? warnings = null)
    {
        return SolutionPortResolver.ResolvePort(
            solution,
            GlobalPort,
            _ => fileContent,
            warnings == null ? (Action<string>?)null : warnings.Add);
    }

    [Fact]
    public void NoSolution_UsesGlobalPort()
    {
        var called = false;
        var port = SolutionPortResolver.ResolvePort(
            "",
            GlobalPort,
            _ =>
            {
                called = true;
                return "{\"port\": 5051}";
            });

        Assert.Equal(GlobalPort, port);
        Assert.False(called);
    }

    [Fact]
    public void NullSolution_UsesGlobalPort()
    {
        Assert.Equal(GlobalPort, Resolve(null, "{\"port\": 5051}"));
    }

    [Fact]
    public void MissingFile_UsesGlobalPortWithoutWarning()
    {
        var warnings = new List<string>();

        Assert.Equal(GlobalPort, Resolve(SolutionPath, null, warnings));
        Assert.Empty(warnings);
    }

    [Fact]
    public void ValidPort_UsesFilePort()
    {
        var warnings = new List<string>();

        Assert.Equal(5051, Resolve(SolutionPath, "{\"port\": 5051}", warnings));
        Assert.Empty(warnings);
    }

    [Fact]
    public void ReadsTheOverrideFilePath()
    {
        string? requested = null;

        SolutionPortResolver.ResolvePort(
            SolutionPath,
            GlobalPort,
            path =>
            {
                requested = path;
                return null;
            });

        Assert.Equal(SolutionPortResolver.OverrideFilePath(SolutionPath), requested);
    }

    [Theory]
    [InlineData("{\"port\": 0}")]
    [InlineData("{\"port\": -1}")]
    [InlineData("{\"port\": 70000}")]
    [InlineData("{\"port\": 99999999999999999999}")]
    public void PortOutOfRange_UsesGlobalPortAndWarns(string content)
    {
        var warnings = new List<string>();

        Assert.Equal(GlobalPort, Resolve(SolutionPath, content, warnings));

        var warning = Assert.Single(warnings);
        Assert.Contains(SolutionPortResolver.OverrideFilePath(SolutionPath)!, warning);
    }

    [Theory]
    [InlineData("{\"port\": \"abc\"}")]
    [InlineData("{\"port\": \"5051\"}")]
    [InlineData("{\"port\": 5051.5}")]
    [InlineData("{\"port\": null}")]
    public void PortNotAnInteger_UsesGlobalPortAndWarns(string content)
    {
        var warnings = new List<string>();

        Assert.Equal(GlobalPort, Resolve(SolutionPath, content, warnings));

        var warning = Assert.Single(warnings);
        Assert.Contains(SolutionPortResolver.OverrideFilePath(SolutionPath)!, warning);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("")]
    [InlineData("[5051]")]
    public void BrokenJson_UsesGlobalPortAndWarns(string content)
    {
        var warnings = new List<string>();

        Assert.Equal(GlobalPort, Resolve(SolutionPath, content, warnings));

        var warning = Assert.Single(warnings);
        Assert.Contains(SolutionPortResolver.OverrideFilePath(SolutionPath)!, warning);
    }

    [Fact]
    public void MissingPortField_UsesGlobalPortAndWarns()
    {
        var warnings = new List<string>();

        Assert.Equal(GlobalPort, Resolve(SolutionPath, "{\"other\": 1}", warnings));

        var warning = Assert.Single(warnings);
        Assert.Contains(SolutionPortResolver.OverrideFilePath(SolutionPath)!, warning);
    }

    [Fact]
    public void OverrideFilePath_IsVsFolderNextToSolution()
    {
        var path = SolutionPortResolver.OverrideFilePath(SolutionPath);

        Assert.Equal(
            Path.Combine(Path.GetDirectoryName(SolutionPath)!, ".vs", "vs-mcp.json"),
            path);
    }

    [Fact]
    public void OverrideFilePath_IsNullWithoutSolution()
    {
        Assert.Null(SolutionPortResolver.OverrideFilePath(null));
        Assert.Null(SolutionPortResolver.OverrideFilePath(""));
    }
}

public class SolutionPortCoordinatorTests
{
    private sealed class Harness
    {
        public int? CurrentPort;
        public readonly List<string> Calls = new List<string>();
        public readonly List<string> Logs = new List<string>();
        public readonly SolutionPortCoordinator Coordinator;

        public Harness(int? currentPort)
        {
            CurrentPort = currentPort;
            Coordinator = new SolutionPortCoordinator(
                () => CurrentPort,
                () =>
                {
                    Calls.Add("stop");
                    CurrentPort = null;
                    return Task.CompletedTask;
                },
                Logs.Add);
        }

        public Task<bool> EnsureAsync(int port)
        {
            return Coordinator.EnsurePortAsync(
                port,
                () =>
                {
                    Calls.Add("start:" + port);
                    CurrentPort = port;
                    return Task.CompletedTask;
                },
                "test");
        }
    }

    [Fact]
    public async Task NotRunning_Starts()
    {
        var harness = new Harness(null);

        Assert.True(await harness.EnsureAsync(5051));

        Assert.Equal(new[] { "start:5051" }, harness.Calls);
    }

    [Fact]
    public async Task SamePort_DoesNothing()
    {
        var harness = new Harness(5051);

        Assert.False(await harness.EnsureAsync(5051));

        Assert.Empty(harness.Calls);
    }

    [Fact]
    public async Task DifferentPort_StopsThenStarts()
    {
        var harness = new Harness(5050);

        Assert.True(await harness.EnsureAsync(5051));

        Assert.Equal(new[] { "stop", "start:5051" }, harness.Calls);
        Assert.NotEmpty(harness.Logs);
    }
}
