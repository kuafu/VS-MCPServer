using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;

namespace CodingWithCalvin.MCPServer.ToolWindows;

/// <summary>
/// Dockable window that shows which port this Visual Studio instance serves and whether it works.
/// </summary>
[Guid(WindowGuid)]
public sealed class ServerStatusWindow : ToolWindowPane
{
    public const string WindowGuid = "5d1f0f0c-6f0b-4e0e-9f7c-2a7b6c1e1154";

    internal const string Title = "MCP 状态";

    public ServerStatusWindow()
        : base(null)
    {
        Caption = Title;
        Content = new ServerStatusControl();
    }
}
