using Gwire.Models;
using Gwire.Models.Pairs;
using System.Text.Json.Serialization;
using System.Numerics;

namespace Gwire.Models.Base;

/// <summary>
/// An electrical element between existing connection points of its part.
/// Each subclass owns its terminals; their number depends on the element type.
/// Unlike a connection group, a pair does not represent a direct connection.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(CoilPair), "coil")]
[JsonDerivedType(typeof(ResistorPair), "resistor")]
[JsonDerivedType(typeof(CapacitorPair), "capacitor")]
[JsonDerivedType(typeof(Potentiometer), "potentiometer")]
[JsonDerivedType(typeof(BalancePotentiometer), "balancePotentiometer")]
[JsonDerivedType(typeof(OutputPair), "output")]
public abstract class ConnectionPair
{
    [JsonIgnore]
    /// <summary>
    /// Used in the UI to display a human-readable name for the type of connection pair.
    /// </summary>
    public abstract string TypeName { get; }
    /// <summary>
    /// Pair internal name
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Whether the pair's values are shown as one text on the part, in the part editor and in the scheme.
    /// </summary>
    public bool ShowValue { get; set; }

    /// <summary>
    /// Center of the value text in part coordinates.
    /// </summary>
    public Point ValuePosition { get; set; }

    /// <summary>
    /// The terminals of this element in their fixed order. The part adds and removes exactly these points.
    /// </summary>
    public abstract IReadOnlyList<ConnectionPoint> GetPoints();

    public abstract Complex? GetImpedance(double frequency);

    /// <summary>
    /// Internal connections this element creates between its own terminals.
    /// </summary>
    public abstract IEnumerable<ElectricalConnection> GetElectricalConnections();

    public bool Contains(ConnectionPoint point) => GetPoints().Any(terminal => ReferenceEquals(terminal, point));

    /// <summary>
    /// Clones the element and maps its terminals to the cloned points of the part.
    /// </summary>
    public abstract ConnectionPair Clone(IReadOnlyDictionary<ConnectionPoint, ConnectionPoint> clonedPoints);

    /// <summary>
    /// A copy that keeps this pair's own points; it holds the pair's values, for example as a draft or for undo.
    /// </summary>
    public ConnectionPair CopyWithSamePoints() => Clone(GetPoints().ToDictionary(point => point, point => point));

    /// <summary>
    /// Copies the values a scheme can change (resistance, capacitance, …) from a pair of the same type.
    /// </summary>
    public abstract void CopyValuesFrom(ConnectionPair source);

    /// <summary>
    /// The pair's values with units and SI prefixes, separated by commas, for example "6 kΩ, 2.5 H".
    /// </summary>
    public abstract string GetValueText();

    /// <summary>
    /// Where the value text goes when it is turned on: the middle between the pair's points.
    /// </summary>
    public Point GetDefaultValuePosition()
    {
        var points = GetPoints();
        return new Point(points.Average(point => point.LocalPosition.X), points.Average(point => point.LocalPosition.Y));
    }

    /// <summary>
    /// A value in base units (Ω, F, H) with an SI prefix, for example "47 nF".
    /// </summary>
    protected static string FormatValue(double value, string unit)
    {
        string[] prefixes = ["p", "n", "µ", "m", "", "k", "M", "G"];
        if (!double.IsFinite(value) || value == 0)
        {
            return FormattableString.Invariant($"{value} {unit}");
        }
        var exponent = Math.Clamp((int)Math.Floor(Math.Log10(Math.Abs(value)) / 3), -4, 3);
        return FormattableString.Invariant($"{value / Math.Pow(1000, exponent):0.###} {prefixes[exponent + 4]}{unit}");
    }
}
