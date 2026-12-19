using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using System.Numerics;

namespace Gwire.Services;

/// <summary>
/// Shares physical connections with path tracing. Points connected by cables, wires or closed contacts (0 Ω) are one
/// node; the parts between nodes form the graph. The selected source's internal connection remains available to the
/// calculation, but cannot close its own path.
/// </summary>
internal class SignalNetwork
{
    private readonly Dictionary<ConnectionPoint, HashSet<ConnectionPoint>> adjacency = [];

    /// <summary>
    /// Connections with an impedance: parts that change the signal.
    /// </summary>
    public IReadOnlyList<ElectricalConnection> Parts { get; }

    /// <summary>
    /// Connections with no impedance: cables, wires and closed contacts, which only carry the signal.
    /// </summary>
    public IReadOnlyList<ElectricalConnection> Wires { get; }

    /// <summary>
    /// Each point mapped to the point that represents its node.
    /// </summary>
    public IReadOnlyDictionary<ConnectionPoint, ConnectionPoint> Nodes { get; }

    public SignalNetwork(Circuit circuit, CoilPair source)
    {
        var points = circuit.Parts.SelectMany(part => part.Points).ToHashSet();
        var parts = new List<ElectricalConnection>();
        var wires = new List<ElectricalConnection>();
        var idealConnections = new HashSet<(ConnectionPoint, ConnectionPoint)>();
        var candidates = circuit.Parts.SelectMany(part => part.GetElectricalConnections())
            .Concat(points.SelectMany(point => point.ConnectionPoints.Select(connected => new ElectricalConnection(point, connected))));
        foreach (var connection in candidates)
        {
            var (from, to) = (connection.From, connection.To);
            if (!points.Contains(from) || !points.Contains(to) || ReferenceEquals(from, to))
            {
                continue;
            }
            var impedance = connection.GetImpedance(SignalSpectrum.Frequencies[0]);
            if (impedance is null)
            {
                continue;
            }
            if (connection.Pair is null && connection.Resistance == 0
                && (idealConnections.Contains((to, from)) || !idealConnections.Add((from, to))))
            {
                continue;
            }
            (impedance == Complex.Zero ? wires : parts).Add(connection);
        }

        var nodes = points.ToDictionary(point => point, point => point);
        ConnectionPoint Find(ConnectionPoint point)
        {
            while (!ReferenceEquals(nodes[point], point))
            {
                point = nodes[point];
            }
            return point;
        }
        foreach (var wire in wires)
        {
            var (from, to) = (Find(wire.From), Find(wire.To));
            if (!ReferenceEquals(from, to))
            {
                nodes[from] = to;
            }
        }
        foreach (var point in points)
        {
            nodes[point] = Find(point);
        }

        foreach (var part in parts.Where(part => !ReferenceEquals(part.Pair, source)))
        {
            var (from, to) = (nodes[part.From], nodes[part.To]);
            if (!adjacency.ContainsKey(from))
            {
                adjacency[from] = [];
            }
            if (!adjacency.ContainsKey(to))
            {
                adjacency[to] = [];
            }
            adjacency[from].Add(to);
            adjacency[to].Add(from);
        }
        Parts = parts;
        Wires = wires;
        Nodes = nodes;
    }

    /// <summary>
    /// The nodes connected to a node by a part.
    /// </summary>
    public IEnumerable<ConnectionPoint> GetNeighbors(ConnectionPoint node) =>
        adjacency.TryGetValue(node, out var neighbors) ? neighbors : [];
}
