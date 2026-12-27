using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;

namespace Gwire.Services;

/// <summary>
/// Finds every part on a simple path between the nodes of a coil's terminals, as pairs of nodes.
/// Uses the same biconnected-block approach as source-ground path highlighting,
/// without enumerating exponentially many paths through parallel branches.
/// </summary>
internal static class SignalPathFinder
{
    /// <summary>
    /// The coil's pin where its signal leaves it and the output it goes through, or null when the coil is not shown.
    /// For each output (in circuit order) and each coil pin, checks whether a simple path (no node repeats) runs from
    /// the pin to the output's Signal pin, through the output to its Ground pin, and on to the coil's other pin, over
    /// parts other than the coil.
    /// The first output for which exactly one pin passes decides; no pin or both pins passing means not shown.
    /// </summary>
    public static (ConnectionPoint Pin, OutputPair Output)? FindStartPin(
        CoilPair coil, SignalNetwork network, IReadOnlyList<OutputPair> outputs)
    {
        foreach (var output in outputs)
        {
            if (!network.Parts.Any(part => ReferenceEquals(part.Pair, output)))
            {
                continue;
            }
            // Every part with an impedance except the coil and the output being tested, between their nodes.
            var edges = network.Parts.Where(part => !ReferenceEquals(part.Pair, coil) && !ReferenceEquals(part.Pair, output))
                .Select(part => (From: network.Nodes[part.From], To: network.Nodes[part.To])).ToList();
            var passes1 = Passes(coil.Point1, coil.Point2, output, network, edges);
            var passes2 = Passes(coil.Point2, coil.Point1, output, network, edges);
            if (passes1 != passes2)
            {
                return (passes1 ? coil.Point1 : coil.Point2, output);
            }
        }
        return null;
    }

    /// <summary>
    /// Whether a simple path runs pin -> output Signal pin -> (output) -> output Ground pin -> other pin.
    /// </summary>
    private static bool Passes(ConnectionPoint pin, ConnectionPoint otherPin, OutputPair output, SignalNetwork network,
        List<(ConnectionPoint From, ConnectionPoint To)> edges)
    {
        var start = network.Nodes[pin];
        var end = network.Nodes[otherPin];
        var signal = network.Nodes[output.Point1];
        var ground = network.Nodes[output.Point2];
        if (ReferenceEquals(start, end) || ReferenceEquals(start, ground)
            || ReferenceEquals(signal, ground) || ReferenceEquals(signal, end))
        {
            return false;
        }

        IEnumerable<ConnectionPoint> Neighbors(ConnectionPoint node) => edges
            .Where(edge => ReferenceEquals(edge.From, node) || ReferenceEquals(edge.To, node))
            .Select(edge => ReferenceEquals(edge.From, node) ? edge.To : edge.From);

        // Backtracking over simple paths: from node to target without using a node twice or entering an avoided node;
        // when the target is reached, next continues the path.
        bool Search(ConnectionPoint node, ConnectionPoint target, HashSet<ConnectionPoint> used,
            IReadOnlySet<ConnectionPoint> avoid, Func<bool> next)
        {
            if (ReferenceEquals(node, target))
            {
                return next();
            }
            foreach (var neighbor in Neighbors(node).Where(neighbor => !used.Contains(neighbor) && !avoid.Contains(neighbor)).ToList())
            {
                used.Add(neighbor);
                if (Search(neighbor, target, used, avoid, next))
                {
                    return true;
                }
                used.Remove(neighbor);
            }
            return false;
        }

        var path = new HashSet<ConnectionPoint> { start };
        return Search(start, signal, path, new HashSet<ConnectionPoint> { end, ground }, () =>
        {
            path.Add(ground);
            var found = Search(ground, end, path, new HashSet<ConnectionPoint>(), () => true);
            path.Remove(ground);
            return found;
        });
    }

    public static IReadOnlyList<(ConnectionPoint From, ConnectionPoint To)> FindConnections(
        CoilPair coil, SignalNetwork network)
    {
        var source = network.Nodes[coil.Point1];
        var destination = network.Nodes[coil.Point2];
        // A coil whose terminals are one node is shorted.
        if (ReferenceEquals(source, destination))
        {
            return [];
        }
        var discovery = new Dictionary<ConnectionPoint, int>();
        var lowest = new Dictionary<ConnectionPoint, int>();
        var reachesDestination = new HashSet<ConnectionPoint>();
        var edges = new Stack<(ConnectionPoint From, ConnectionPoint To)>();
        var pending = new Stack<(ConnectionPoint Point, ConnectionPoint? Parent, ConnectionPoint[] Neighbors, int NextIndex)>();
        var connections = new List<(ConnectionPoint From, ConnectionPoint To)>();

        void AddPoint(ConnectionPoint point, ConnectionPoint? parent)
        {
            discovery[point] = discovery.Count;
            lowest[point] = discovery[point];
            if (ReferenceEquals(point, destination))
            {
                reachesDestination.Add(point);
            }
            var neighbors = network.GetNeighbors(point).ToArray();
            pending.Push((point, parent, neighbors, 0));
        }

        AddPoint(source, null);
        while (pending.TryPop(out var frame))
        {
            var (point, parent, neighbors, nextIndex) = frame;
            if (nextIndex < neighbors.Length)
            {
                pending.Push((point, parent, neighbors, nextIndex + 1));
                var connected = neighbors[nextIndex];
                if (ReferenceEquals(connected, parent))
                {
                    continue;
                }
                if (!discovery.TryGetValue(connected, out var connectedOrder))
                {
                    edges.Push((point, connected));
                    AddPoint(connected, point);
                }
                else if (connectedOrder < discovery[point])
                {
                    edges.Push((point, connected));
                    lowest[point] = Math.Min(lowest[point], connectedOrder);
                }
                continue;
            }

            if (parent is null)
            {
                continue;
            }
            var containsDestination = reachesDestination.Contains(point);
            if (containsDestination)
            {
                reachesDestination.Add(parent);
            }
            lowest[parent] = Math.Min(lowest[parent], lowest[point]);
            if (lowest[point] < discovery[parent])
            {
                continue;
            }

            // Keep only blocks on the source-to-destination branch. A dangling loop
            // has no simple path to the destination and is excluded just like a leaf.
            (ConnectionPoint From, ConnectionPoint To) edge;
            do
            {
                edge = edges.Pop();
                if (containsDestination)
                {
                    connections.Add(edge);
                }
            }
            while (!ReferenceEquals(edge.From, parent) || !ReferenceEquals(edge.To, point));
        }

        return connections;
    }
}
