using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Services;

namespace Gwire.Models;

/// <summary>
/// Holds the scheme and editor settings across navigation within the application.
/// </summary>
public sealed class SchemeEditorState
{
    private bool showSourceGroundPair;
    private bool showSignalMode;

    /// <summary>
    /// The scheme currently being edited, including its parts, connections, and metadata.
    /// </summary>
    public Circuit Circuit { get; set; } = new();

    /// <summary>
    /// The repository or local scheme this one was opened from or saved to, or null for a new or imported scheme.
    /// </summary>
    public GwireSchemeInfo? Source { get; set; }

    /// <summary>
    /// Whether the scheme opened last before a reload was already looked up, or another one was set since.
    /// </summary>
    public bool LastOpenedRestored { get; set; }

    /// <summary>
    /// The part or cable selected on the canvas, or null when nothing is selected.
    /// </summary>
    public BaseCircuitPart? SelectedPart { get; set; }

    /// <summary>
    /// The source and ground terminal pairs used by the scheme editor, including their attachments.
    /// </summary>
    public List<SourceGroundPair> SourceGroundPairs { get; } = [new()];

    /// <summary>
    /// The canvas scale factor, where 1 represents 100 percent zoom.
    /// </summary>
    public float Zoom { get; set; } = 1;

    /// <summary>
    /// The horizontal coordinate of the visible canvas origin in scheme units.
    /// </summary>
    public float ViewportX { get; set; }

    /// <summary>
    /// The vertical coordinate of the visible canvas origin in scheme units.
    /// </summary>
    public float ViewportY { get; set; }

    /// <summary>
    /// Whether pan mode is selected with the toolbar button, excluding the temporary Shift or Space override.
    /// </summary>
    public bool PanEnabled { get; set; }

    /// <summary>
    /// Whether clicks on the canvas draw cables. Pan mode has priority over it.
    /// </summary>
    public bool CableModeEnabled { get; set; }

    /// <summary>
    /// Whether new bend points of cables are rounded instead of sharp. Existing bend points do not change.
    /// </summary>
    public bool RoundedBendsEnabled { get; set; }

    /// <summary>
    /// Whether the panel for editing the scheme name, description, and tags is expanded.
    /// </summary>
    public bool ShowDetails { get; set; }

    /// <summary>
    /// Whether each cable shows its element number (its index in <see cref="Circuit.Parts"/>, as the MCP tools use it).
    /// </summary>
    public bool ShowCableNumbers { get; set; }

    /// <summary>
    /// Whether source and ground terminals are displayed on the canvas.
    /// </summary>
    public bool ShowSourceGroundPair
    {
        get => showSourceGroundPair;
        set
        {
            showSourceGroundPair = value;
            if (value)
            {
                showSignalMode = false;
                OpenSignalPopups.Clear();
            }
        }
    }

    /// <summary>
    /// Whether signal mode is selected instead of source-ground tracing.
    /// </summary>
    public bool ShowSignalMode
    {
        get => showSignalMode;
        set
        {
            showSignalMode = value;
            if (value)
            {
                showSourceGroundPair = false;
            }
            else
            {
                OpenSignalPopups.Clear();
            }
        }
    }

    /// <summary>
    /// Points whose signal popup is open in signal mode, at most one per spot (a point and the points connected to it).
    /// Cleared when signal mode is turned off.
    /// </summary>
    public List<ConnectionPoint> OpenSignalPopups { get; } = [];

    /// <summary>
    /// Parts whose coil signals are hidden in signal mode. Not saved; cleared when a scheme is set.
    /// </summary>
    public HashSet<CircuitPart> HiddenSignalParts { get; } = [];

    /// <summary>
    /// The name, description, and tags recorded when the scheme was created or loaded, used to detect unsaved metadata changes.
    /// </summary>
    public (string Name, string Description, string[] Tags) UnchangedSchemeDetails { get; set; } = (string.Empty, string.Empty, []);
}
