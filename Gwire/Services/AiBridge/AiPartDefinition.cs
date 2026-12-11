using System.ComponentModel;

namespace Gwire.Services;

/// <summary>
/// A part described by the AI for the create_part tool. The file is compiled into both Gwire and Gwire.Mcp (linked),
/// so the MCP tool schema and the app read the same shape; it uses only System types.
/// <c>AiBridgeCommands</c> maps it to a <c>CircuitPart</c>.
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

    [Description("Optional artwork: a complete <svg> element with a viewBox, drawn over the part area.")]
    public string? SvgMarkup { get; set; }

    [Description("X offset of the artwork inside the part area.")]
    public float SvgX { get; set; }

    [Description("Y offset of the artwork inside the part area.")]
    public float SvgY { get; set; }

    [Description("Rotation of the artwork in degrees.")]
    public int SvgRotation { get; set; }

    [Description("Optional value text shown on the part in the scheme, for example \"500k\" or \"22nF\".")]
    public string? CustomTextValue { get; set; }

    [Description("X position of the value text. Default 120.")]
    public float ValueX { get; set; } = 120;

    [Description("Y position of the value text. Default 80.")]
    public float ValueY { get; set; } = 80;
}

/// <summary>A pin of an <see cref="AiPartDefinition"/>.</summary>
public class AiPinDefinition
{
    [Description("Unique pin label, for example \"1\", \"Hot\", \"Lug A\".")]
    public string Label { get; set; } = string.Empty;

    [Description("X position of the pin inside the part area.")]
    public float X { get; set; }

    [Description("Y position of the pin inside the part area.")]
    public float Y { get; set; }
}

/// <summary>An electrical element of an <see cref="AiPartDefinition"/>.</summary>
public class AiElementDefinition
{
    [Description("Element type: coil, resistor, capacitor, output, or potentiometer.")]
    public string Type { get; set; } = string.Empty;

    [Description("Element name. Required for potentiometers.")]
    public string Name { get; set; } = string.Empty;

    [Description("Pin labels of the element: two pins (coil: signal then ground; output: signal then ground), or three for a potentiometer (A, W = wiper, B).")]
    public List<string> Pins { get; set; } = [];

    [Description("Resistance in ohms: resistor value, potentiometer track (required), or coil DC resistance (default 6000).")]
    public double? Resistance { get; set; }

    [Description("Coil inductance in henries (default 2.5).")]
    public double? Inductance { get; set; }

    [Description("Capacitance in farads, for example 2.2e-8 for 22 nF.")]
    public double? Capacitance { get; set; }

    [Description("Output input impedance in ohms (default 1000000).")]
    public double? InputImpedance { get; set; }

    [Description("Coil color used in signal mode, #rrggbb.")]
    public string? Color { get; set; }

    [Description("Coil winding: CW or CCW.")]
    public string? Winding { get; set; }

    [Description("Coil magnet polarity: North or South.")]
    public string? Polarity { get; set; }

    [Description("Potentiometer wiper position: 0, 25, 50, 75, or 100 (default 100).")]
    public int? Position { get; set; }
}

/// <summary>A group of states of an <see cref="AiPartDefinition"/>.</summary>
public class AiStateGroupDefinition
{
    [Description("Group label, for example \"Position\" or \"Push-pull\".")]
    public string Label { get; set; } = "State";

    [Description("States of the group. The first state is active when the part is placed.")]
    public List<AiStateDefinition> States { get; set; } = [];
}

/// <summary>A state of an <see cref="AiStateGroupDefinition"/>.</summary>
public class AiStateDefinition
{
    [Description("State label, for example \"Bridge\", \"Up\", \"Position 1\".")]
    public string Label { get; set; } = string.Empty;

    [Description("Groups of pin labels connected together while this state is active; each group has at least two pins.")]
    public List<List<string>> Connections { get; set; } = [];
}
