using Gwire.Models.Signal;
using System.Text.Json.Serialization;

namespace Gwire.Models.Base;

/// <summary>
/// A pair with two terminals and one connection between them, which exists while the pair has an impedance.
/// </summary>
public abstract class TwoPointPair : ConnectionPair
{
    [JsonRequired]
    public ConnectionPoint Point1 { get; set; } = default!;

    [JsonRequired]
    public ConnectionPoint Point2 { get; set; } = default!;

    public override IReadOnlyList<ConnectionPoint> GetPoints() => [Point1, Point2];

    public override IEnumerable<ElectricalConnection> GetElectricalConnections()
    {
        if (GetImpedance(SignalSpectrum.Frequencies[0]) is not null)
        {
            yield return new ElectricalConnection(Point1, Point2, this);
        }
    }

    public override ConnectionPair Clone(IReadOnlyDictionary<ConnectionPoint, ConnectionPoint> clonedPoints)
    {
        var clone = (TwoPointPair)MemberwiseClone();
        clone.Point1 = clonedPoints[Point1];
        clone.Point2 = clonedPoints[Point2];
        return clone;
    }
}
