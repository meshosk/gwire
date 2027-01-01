using System.ComponentModel;


namespace Gwire.Services.AiBridge.Models;

/// <summary>
/// A part described by the AI for the create_part tool. The file is compiled into both Gwire and Gwire.Mcp (linked),
/// so the MCP tool schema and the app read the same shape; it uses only System types.
/// <c>PartCommands</c> maps it to a <c>CircuitPart</c>.
/// </summary>
[Description("A guitar wiring component. Coordinates start in the top-left corner of the part. Pins are referenced by their unique, non-empty labels.")]
public class AiPartDefinition
{
    [Description("Part name, for example \"Mini toggle DPDT on-on\".")]
    public string Name { get; set; } = string.Empty;

    [Description("What the part is, its type and values.")]
    public string Description { get; set; } = string.Empty;

    [Description("Part tags, only from list_tags.")]
    public List<string> Tags { get; set; } = [];

    [Description("Width of the part, default 500.")]
    public int Width { get; set; } = 500;

    [Description("Height of the part, default 500.")]
    public int Height { get; set; } = 500;

    [Description("Connection points of the part: lugs, terminals, wires.")]
    public List<AiPinDefinition> Pins { get; set; } = [];

    [Description("Electrical elements between pins. A pin can belong to only one.")]
    public List<AiElementDefinition> Elements { get; set; } = [];

    [Description("Independently switched groups of states, for example the positions of a switch or a push-pull pot. Empty without switching.")]
    public List<AiStateGroupDefinition> StateGroups { get; set; } = [];

    [Description("Artwork: a complete <svg> with a viewBox. For an existing file use svgFile. Keep it compact, mark every pin with a circle id=\"pin-<label>\" (opacity 0) at its solder point, and use the viewBox size as width and height.")]
    public string? SvgMarkup { get; set; }

    [Description("X offset of the artwork.")]
    public float SvgX { get; set; }

    [Description("Y offset of the artwork.")]
    public float SvgY { get; set; }

    [Description("Artwork rotation in degrees.")]
    public int SvgRotation { get; set; }

    [Description("Value text shown on the part, for example \"500k\".")]
    public string? CustomTextValue { get; set; }

    [Description("X of the value text center, default 120.")]
    public float ValueX { get; set; } = 120;

    [Description("Y of the value text center, default 80.")]
    public float ValueY { get; set; } = 80;
}
