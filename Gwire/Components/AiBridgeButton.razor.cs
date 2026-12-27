using Gwire.Services;
using Gwire.Services.AiBridge;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components;

/// <summary>
/// The AI bridge button in the editor toolbars: turns <see cref="AiBridgeService"/> on or off and shows its connection
/// status.
/// </summary>
public partial class AiBridgeButton : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private AiBridgeService AiBridge { get; set; } = default!;

    /// <summary>
    /// Extra CSS classes of the button, for example its margin in the toolbar.
    /// </summary>
    [Parameter]
    public string? Class { get; set; }

    #endregion

    private string ButtonClass => AiBridge.ConnectionStatus switch
    {
        AiBridgeConnectionStatus.Connected => "btn-success",
        AiBridgeConnectionStatus.Connecting => "btn-outline-warning",
        _ => "btn-outline-secondary"
    };

    private string Title => AiBridge.ConnectionStatus switch
    {
        AiBridgeConnectionStatus.Connected => "AI bridge: connected to the Gwire MCP server (click to disconnect)",
        AiBridgeConnectionStatus.Connecting => "AI bridge: waiting for the Gwire MCP server (click to stop)",
        _ => "AI bridge: off (click to connect to the Gwire MCP server)"
    };

    protected override void OnInitialized() => AiBridge.ConnectionStatusChanged += StateHasChanged;

    public void Dispose() => AiBridge.ConnectionStatusChanged -= StateHasChanged;
}
