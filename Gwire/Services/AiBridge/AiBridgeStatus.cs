namespace Gwire.Services;

/// <summary>
/// The connection state of <see cref="AiBridgeService"/>.
/// </summary>
public enum AiBridgeStatus
{
    /// <summary>Turned off by the user.</summary>
    Off,

    /// <summary>Turned on and trying to connect to the Gwire MCP server every second.</summary>
    Connecting,

    /// <summary>Connected to the Gwire MCP server.</summary>
    Connected
}
