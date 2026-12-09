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
}
