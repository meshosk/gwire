using System.ComponentModel;


namespace Gwire.Services.AiBridge.Models;

/// <summary>
/// A part described by the AI for the create_part tool. The file is compiled into both Gwire and Gwire.Mcp (linked),
/// so the MCP tool schema and the app read the same shape; it uses only System types.
/// <c>PartCommands</c> maps it to a <c>CircuitPart</c>.
/// </summary>
[Description("A Gwire part (guitar wiring component). Coordinates are in part units with the origin in the top-left corner. Pins are referenced by their labels, which must be unique and not empty.")]
public class AiPartDefinition
{
    [Description("Part name, for example \"Mini toggle DPDT on-on\" or \"Strat single coil\".")]
    public string Name { get; set; } = string.Empty;

    [Description("Description of the part: what it is, its type and values.")]
    public string Description { get; set; } = string.Empty;

    [Description("Tags of the part. Only tags returned by list_tags are allowed.")]
    public List<string> Tags { get; set; } = [];

    [Description("Width of the part area. Default 500.")]
    public int Width { get; set; } = 500;

    [Description("Height of the part area. Default 500.")]
    public int Height { get; set; } = 500;

    [Description("Connection points (lugs, terminals, wires) of the part.")]
    public List<AiPinDefinition> Pins { get; set; } = [];

    [Description("Electrical elements between pins: coils, resistors, capacitors, outputs, and potentiometers. A pin can belong to at most one element.")]
    public List<AiElementDefinition> Elements { get; set; } = [];

    [Description("Independently switchable groups of states, for example the positions of a switch or of each pole of a push-pull pot. Leave empty for parts without switching.")]
    public List<AiStateGroupDefinition> StateGroups { get; set; } = [];

    [Description("Optional artwork: a complete <svg> element with a viewBox, drawn over the part area. Prefer svgFile of create_part for an existing file. When generating, keep it compact (paths, few attributes, rounded numbers), mark every pin with a circle id=\"pin-<label>\" (opacity 0) at its solder point, and use the viewBox size as width and height so pin positions match.")]
    public string? SvgMarkup { get; set; }

    [Description("X offset of the artwork inside the part area.")]
    public float SvgX { get; set; }

    [Description("Y offset of the artwork inside the part area.")]
    public float SvgY { get; set; }

    [Description("Rotation of the artwork in degrees.")]
    public int SvgRotation { get; set; }

    [Description("Optional value text shown on the part in the scheme, for example \"500k\" or \"22nF\".")]
    public string? CustomTextValue { get; set; }

    [Description("X of the center of the value text. Default 120.")]
    public float ValueX { get; set; } = 120;

    [Description("Y of the center of the value text. Default 80.")]
    public float ValueY { get; set; } = 80;
}
