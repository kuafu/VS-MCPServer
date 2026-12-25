using System;
using System.Threading.Tasks;

namespace CodingWithCalvin.MCPServer.Services;

public struct ServerStartSettings
{
    public string BindingAddress;
    public int Port;
    public string ServerName;
    public string LogLevel;
    public int LogRetentionDays;
    public Microsoft.VisualStudio.Shell.Interop.IVsOutputWindowPane? OutputPane;
}

public interface IServerProcessManager
{
    bool IsRunning { get; }

    /// <summary>Port the running server was started on, or null when it is not running.</summary>
    int? CurrentPort { get; }

    /// <summary>When the running server process was launched, or null when it is not running.</summary>
    DateTime? StartedAtUtc { get; }

    string? LogFilePath { get; }

    Task StartAsync(ServerStartSettings settings);
    Task StopAsync();
}
