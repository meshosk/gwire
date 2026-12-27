using Gwire.Models.Base;
using System.Text.Json.Serialization;

namespace Gwire.Models.Pairs;

/// <summary>
/// Two potentiometer sections on one shaft that work in reverse, for blending two signals.
/// A, W, B are the terminals of the first section, A2, W2, B2 of the second one. In the center both
/// wipers are at full (connected to A and A2); turning to 0 lowers only the second section, to 100 only the first.
/// </summary>
public class BalancePotentiometer : Potentiometer
{
    [JsonIgnore]
    public override string TypeName => "Balance potentiometer";

    [JsonRequired]
    public ConnectionPoint A2 { get; set; } = default!;

    [JsonRequired]
    public ConnectionPoint W2 { get; set; } = default!;

    [JsonRequired]
    public ConnectionPoint B2 { get; set; } = default!;

    public BalancePotentiometer()
    {
        Position = 50;
    }

    public override IReadOnlyList<ConnectionPoint> GetPoints() => [A, W, B, A2, W2, B2];

    public override IEnumerable<ElectricalConnection> GetElectricalConnections()
    {
        if (IsValid)
        {
            // Each section stays at full over its half of the rotation and falls linearly over the other half.
            var level = Math.Min(100, 2 * (100 - Position));
            var level2 = Math.Min(100, 2 * Position);
            yield return new ElectricalConnection(A, W, Resistance: Resistance * (100 - level) / 100, Potentiometer: this);
            yield return new ElectricalConnection(W, B, Resistance: Resistance * level / 100, Potentiometer: this);
            yield return new ElectricalConnection(A2, W2, Resistance: Resistance * (100 - level2) / 100, Potentiometer: this);
            yield return new ElectricalConnection(W2, B2, Resistance: Resistance * level2 / 100, Potentiometer: this);
        }
    }

    public override ConnectionPair Clone(IReadOnlyDictionary<ConnectionPoint, ConnectionPoint> clonedPoints)
    {
        var clone = (BalancePotentiometer)base.Clone(clonedPoints);
        clone.A2 = clonedPoints[A2];
        clone.W2 = clonedPoints[W2];
        clone.B2 = clonedPoints[B2];
        return clone;
    }
}
