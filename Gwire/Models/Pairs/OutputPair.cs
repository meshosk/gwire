using Gwire.Models;
using Gwire.Models.Base;
using System.Text.Json.Serialization;
using System.Numerics;

namespace Gwire.Models.Pairs;

/// <summary>
/// The output of the instrument (output jack): the amplifier input seen between Point1 (Signal, tip)
/// and Point2 (Ground, sleeve).
/// </summary>
public class OutputPair : TwoPointPair
{
    [JsonIgnore]
    public override string TypeName => "Output";

    /// <summary>
    /// Input impedance of what the output is plugged into, in ohms.
    /// </summary>
    public double InputImpedance { get; set; } = 1_000_000;

    public override Complex? GetImpedance(double frequency) => double.IsFinite(InputImpedance) && InputImpedance >= 0
        ? new Complex(InputImpedance, 0) : null;

    public override string GetValueText() => FormatValue(InputImpedance, "Ω");

    public override void CopyValuesFrom(ConnectionPair source)
    {
        var values = (OutputPair)source;
        InputImpedance = values.InputImpedance;
    }
}
