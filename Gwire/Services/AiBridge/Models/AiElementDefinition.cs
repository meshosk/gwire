using System.ComponentModel;

namespace Gwire.Services.AiBridge.Models;

/// <summary>An electrical element of an <see cref="AiPartDefinition"/>.</summary>
public class AiElementDefinition
{
    [Description("Element type: coil, resistor, capacitor, output, potentiometer, or balancePotentiometer (two reversed sections on one shaft, both at full in the center).")]
    public string Type { get; set; } = string.Empty;

    [Description("Element name. Required for potentiometers.")]
    public string Name { get; set; } = string.Empty;

    [Description("Pin labels of the element: two pins (coil: signal then ground; output: signal then ground), three for a potentiometer (A, W = wiper, B), or six for a balancePotentiometer (A, W, B of the first section, then of the second; each wiper is connected to its A at full).")]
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

    [Description("Potentiometer wiper position: 0, 25, 50, 75, or 100 (default 100). For a balancePotentiometer 50 is the center (default), 0 silences the second section and 100 the first.")]
    public int? Position { get; set; }

    [Description("Show the element's values with units (for example \"47 nF\" or \"6 kΩ, 2.5 H\") as one text on the part. Default false.")]
    public bool ShowValue { get; set; }

    [Description("X of the center of the value text. Default: in the middle between the element's pins.")]
    public float? ValueX { get; set; }

    [Description("Y of the center of the value text. Default: in the middle between the element's pins.")]
    public float? ValueY { get; set; }
}
