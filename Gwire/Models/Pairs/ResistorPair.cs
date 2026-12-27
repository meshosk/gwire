using Gwire.Models;
using Gwire.Models.Base;
using System.Text.Json.Serialization;
using System.Numerics;

namespace Gwire.Models.Pairs;

public sealed class ResistorPair : TwoPointPair
{
    [JsonIgnore]
    public override string TypeName => "Resistor";

    /// <summary>
    /// Resistance in ohms.
    /// </summary>
    public double Resistance { get; set; }

    public override Complex? GetImpedance(double frequency) => double.IsFinite(Resistance) && Resistance >= 0
        ? new Complex(Resistance, 0) : null;

    public override string GetValueText() => FormatValue(Resistance, "Ω");

    public override void CopyValuesFrom(ConnectionPair source)
    {
        var values = (ResistorPair)source;
        Resistance = values.Resistance;
    }
}
