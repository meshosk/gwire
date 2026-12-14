using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Signal;
using System.Text.Json.Serialization;
using System.Numerics;

namespace Gwire.Models.Pairs;

/// <summary>
/// The output of the instrument (output jack): the amplifier input seen between Point1 (Signal, tip)
/// and Point2 (Ground, sleeve).
/// </summary>
public class OutputPair : ConnectionPair
{
    [JsonIgnore]
    public override string TypeName => "Output";

    [JsonRequired]
    public ConnectionPoint Point1 { get; set; } = default!;

    [JsonRequired]
    public ConnectionPoint Point2 { get; set; } = default!;

    /// <summary>
    /// Input impedance of what the output is plugged into, in ohms.
    /// </summary>
    public double InputImpedance { get; set; } = 1_000_000;

    public override Complex? GetImpedance(double frequency) => double.IsFinite(InputImpedance) && InputImpedance >= 0
        ? new Complex(InputImpedance, 0) : null;

    public override IReadOnlyList<ConnectionPoint> GetPoints() => [Point1, Point2];

    public override IEnumerable<ElectricalConnection> GetElectricalConnections()
    {
        if (GetImpedance(SignalSpectrum.Frequencies[0]) is not null)
        {
            yield return new ElectricalConnection(Point1, Point2, this);
        }
    }

    public override string GetValueText() => FormatValue(InputImpedance, "Ω");

    public override void CopyValuesFrom(ConnectionPair source)
    {
        var values = (OutputPair)source;
        InputImpedance = values.InputImpedance;
    }

    public override ConnectionPair Clone(IReadOnlyDictionary<ConnectionPoint, ConnectionPoint> clonedPoints)
    {
        var clone = (OutputPair)MemberwiseClone();
        clone.Point1 = clonedPoints[Point1];
        clone.Point2 = clonedPoints[Point2];
        return clone;
    }
}
