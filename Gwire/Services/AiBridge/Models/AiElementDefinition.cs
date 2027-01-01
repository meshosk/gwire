using System.ComponentModel;

namespace Gwire.Services.AiBridge.Models;

/// <summary>An electrical element of an <see cref="AiPartDefinition"/>.</summary>
public class AiElementDefinition
{
    [Description("Element type: coil, resistor, capacitor, output, potentiometer, or balancePotentiometer (two reversed sections on one shaft, both full in the center).")]
    public string Type { get; set; } = string.Empty;

    [Description("Element name, required for potentiometers.")]
    public string Name { get; set; } = string.Empty;

    [Description("Pin labels: two (coil and output: signal, ground), three for a potentiometer (A, W = wiper, B), six for a balancePotentiometer (A, W, B of the first section, then of the second). W is connected to A at full.")]
    public List<string> Pins { get; set; } = [];

    [Description("Resistance in ohms, required for resistors and potentiometers; coil default 6000.")]
    public double? Resistance { get; set; }

    [Description("Coil inductance in henries, default 2.5.")]
    public double? Inductance { get; set; }

    [Description("Capacitance in farads, for example 2.2e-8 for 22 nF.")]
    public double? Capacitance { get; set; }

    [Description("Input impedance of an output in ohms, default 1000000.")]
    public double? InputImpedance { get; set; }

    [Description("Coil color in signal mode, #rrggbb.")]
    public string? Color { get; set; }

    [Description("Coil winding: CW or CCW.")]
    public string? Winding { get; set; }

    [Description("Coil magnet polarity: North or South.")]
    public string? Polarity { get; set; }

    [Description("Potentiometer position: 0, 25, 50, 75, or 100 (default). balancePotentiometer: 50 is the center (default), 0 silences the second section, 100 the first.")]
    public int? Position { get; set; }

    [Description("Show the values with units on the part, for example \"47 nF\".")]
    public bool ShowValue { get; set; }

    [Description("X of the value text center, default between the pins.")]
    public float? ValueX { get; set; }

    [Description("Y of the value text center, default between the pins.")]
    public float? ValueY { get; set; }
}
