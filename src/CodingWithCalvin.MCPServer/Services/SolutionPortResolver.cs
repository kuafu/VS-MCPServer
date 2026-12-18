using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CodingWithCalvin.MCPServer.Services;

/// <summary>
/// Resolves the server port for a solution. A solution can override the global port with a
/// <c>.vs/vs-mcp.json</c> file next to the solution file, e.g. <c>{"port": 5051}</c>.
/// </summary>
internal static class SolutionPortResolver
{
    private const string OverrideDirectoryName = ".vs";
    private const string OverrideFileName = "vs-mcp.json";

    /// <summary>
    /// Returns the full path of the per-solution override file, or null when no solution is open.
    /// </summary>
    internal static string? OverrideFilePath(string? solutionFullName)
    {
        if (string.IsNullOrWhiteSpace(solutionFullName))
        {
            return null;
        }

        var solutionDir = Path.GetDirectoryName(solutionFullName);
        if (string.IsNullOrEmpty(solutionDir))
        {
            return null;
        }

        return Path.Combine(solutionDir, OverrideDirectoryName, OverrideFileName);
    }

    /// <summary>
    /// Returns the port to use for the given solution: the override file's port when it is valid,
    /// otherwise <paramref name="globalPort"/>. An invalid override file is reported via
    /// <paramref name="warn"/> and ignored.
    /// </summary>
    /// <param name="readFileOrNull">Returns the file content, or null when the file does not exist.</param>
    internal static int ResolvePort(
        string? solutionFullName,
        int globalPort,
        Func<string, string?> readFileOrNull,
        Action<string>? warn = null)
    {
        var filePath = OverrideFilePath(solutionFullName);
        if (filePath == null)
        {
            return globalPort;
        }

        var content = readFileOrNull(filePath);
        if (content == null)
        {
            return globalPort;
        }

        JObject json;
        try
        {
            json = JObject.Parse(content);
        }
        catch (JsonException ex)
        {
            warn?.Invoke($"Ignoring port override file '{filePath}': invalid JSON ({ex.Message}). Using global port {globalPort}.");
            return globalPort;
        }

        if (!json.TryGetValue("port", StringComparison.OrdinalIgnoreCase, out var portToken))
        {
            warn?.Invoke($"Ignoring port override file '{filePath}': missing \"port\" field. Using global port {globalPort}.");
            return globalPort;
        }

        if (portToken.Type != JTokenType.Integer)
        {
            warn?.Invoke($"Ignoring port override file '{filePath}': \"port\" must be an integer. Using global port {globalPort}.");
            return globalPort;
        }

        // Newtonsoft keeps integers beyond Int64 as BigInteger, so check the stored type instead of converting
        if (!(portToken is JValue { Value: long port }))
        {
            warn?.Invoke($"Ignoring port override file '{filePath}': \"port\" is out of range 1-65535. Using global port {globalPort}.");
            return globalPort;
        }

        if (port < 1 || port > 65535)
        {
            warn?.Invoke($"Ignoring port override file '{filePath}': \"port\" {port} is out of range 1-65535. Using global port {globalPort}.");
            return globalPort;
        }

        return (int)port;
    }

    /// <summary>
    /// Production file reader: null when the file does not exist or cannot be read.
    /// </summary>
    internal static string? ReadFileOrNull(string path, Action<string>? warn = null)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            warn?.Invoke($"Could not read port override file '{path}': {ex.Message}. Using global port.");
            return null;
        }
    }

    /// <summary>
    /// Resolves the port for the given solution using the real file system.
    /// </summary>
    internal static int ResolvePortFromDisk(string? solutionFullName, int globalPort, Action<string>? warn)
    {
        return ResolvePort(solutionFullName, globalPort, path => ReadFileOrNull(path, warn), warn);
    }
}
