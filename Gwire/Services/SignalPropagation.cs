using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using System.Numerics;

namespace Gwire.Services;

/// <summary>
/// One connection reached by a coil's signal: Start is the signal at From, End the signal at To. A part is oriented
/// in the direction the signal flows; a cable points along the path and has the value of its node at both ends.
/// </summary>
internal readonly record struct SignalFlow(
    ElectricalConnection Connection, ConnectionPoint From, ConnectionPoint To, SignalSpectrum Start, SignalSpectrum End);

/// <summary>
/// Spreads one coil's signal from its start pin to its other pin around its loop in three bands.
/// </summary>
internal static class SignalPropagation
{
    /// <summary>
    /// The signal flows from the node of the coil's start pin (where it leaves the coil, see
    /// <see cref="SignalPathFinder.FindStartPin"/>) to the node of its other pin; its phase follows the coil's
    /// Winding × Polarity, flipped when the start pin is Point2. A part changes the signal only at its output: each
    /// node sees the circuit before it as a source (Millman of the routes that join in it, starting with the coil) and
    /// the impedance from it onward to the other pin (Z_after) as its load. A cable never changes the signal; it shows
    /// the value of its node. Only cables between the node's terminals (where loop parts attach, the start pin, the
    /// other pin) are kept; a cable on the shortest path from where the signal enters the node to where it leaves
    /// points along that path.
    /// </summary>
    public static (IReadOnlyDictionary<ConnectionPoint, PointSignal> PointSignals, IReadOnlyList<SignalFlow> Flows) Calculate(
        CoilPair coil, ConnectionPoint start, SignalNetwork network, IReadOnlyList<(ConnectionPoint From, ConnectionPoint To)> paths)
    {
        var end = ReferenceEquals(start, coil.Point1) ? coil.Point2 : coil.Point1;
        var source = network.Nodes[start];
        var ground = network.Nodes[end];

        // Orient the coil's loop from the start pin to the other pin; every node is visited after all nodes that feed it.
        var rank = SignalPathOrientation.Rank(source, ground, paths);
        var order = rank.OrderBy(entry => entry.Value).Select(entry => entry.Key).ToArray();
        var loopPairs = paths.ToHashSet();
        var outgoing = order.ToDictionary(node => node, _ => new List<(ElectricalConnection Connection, ConnectionPoint To)>());
        foreach (var part in network.Parts.Where(part => !ReferenceEquals(part.Pair, coil)))
        {
            var (from, to) = (network.Nodes[part.From], network.Nodes[part.To]);
            if (!loopPairs.Contains((from, to)) && !loopPairs.Contains((to, from)))
            {
                continue;
            }
            if (rank[from] > rank[to])
            {
                (from, to) = (to, from);
            }
            outgoing[from].Add((part, to));
        }

        var bands = SignalSpectrum.Frequencies.Count;
        var levels = order.ToDictionary(node => node, _ => new Complex[bands]);
        var reversed = (coil.Winding == CoilWindingDirection.CW) ^ (coil.Polarity == CoilPolarity.South)
            ^ ReferenceEquals(start, coil.Point2);
        var sign = reversed ? -1 : 1;
        for (var band = 0; band < bands; band++)
        {
            var frequency = SignalSpectrum.Frequencies[band];
            Complex ImpedanceOf(ElectricalConnection connection) => connection.GetImpedance(frequency) ?? Complex.Zero;

            // Z_after: the impedance from each node onward to the other pin, from it (0) backwards; parts in series add
            // up, branches combine in parallel.
            var after = new Dictionary<ConnectionPoint, Complex>();
            foreach (var node in order.Reverse())
            {
                after[node] = Parallel(outgoing[node].Select(branch => ImpedanceOf(branch.Connection) + after[branch.To]))
                    ?? Complex.Zero;
            }

            // Forward: the routes that join in a node combine into its source; its level is what that source gives
            // across Z_after, and every part leaving it is a route with that level and the part's impedance.
            var sources = order.ToDictionary(node => node, _ => new List<(Complex Voltage, Complex Impedance)>());
            sources[source].Add((sign, coil.GetImpedance(frequency) ?? Complex.Zero));
            foreach (var node in order)
            {
                var (voltage, impedance) = CombineSources(sources[node]);
                levels[node][band] = Divide(voltage, impedance, after[node]);
                foreach (var (connection, to) in outgoing[node])
                {
                    sources[to].Add((levels[node][band], ImpedanceOf(connection)));
                }
            }
        }

        var signals = order.ToDictionary(node => node,
            node => SignalSpectrum.FromPhasors(levels[node][0], levels[node][1], levels[node][2]));
        var flows = outgoing.SelectMany(entry => entry.Value.Select(branch =>
        {
            var (connection, to) = branch;
            // Drawn between the part's own points, in the direction of its nodes.
            var (pointFrom, pointTo) = ReferenceEquals(network.Nodes[connection.From], entry.Key)
                ? (connection.From, connection.To) : (connection.To, connection.From);
            return new SignalFlow(connection, pointFrom, pointTo, signals[entry.Key], signals[to]);
        })).ToList();

        // Terminals: the points where a loop part attaches, plus the start pin and the other pin. A cable of a loop node
        // is kept only if it lies between terminals: dangling cables are pruned leaf by leaf and get no signal.
        var terminals = flows.SelectMany(flow => new[] { flow.From, flow.To }).Append(start).Append(end).ToHashSet();
        var wires = network.Wires.Where(wire => signals.ContainsKey(network.Nodes[wire.From])).ToList();
        while (true)
        {
            var degree = wires.SelectMany(wire => new[] { wire.From, wire.To }).CountBy(point => point).ToDictionary();
            if (wires.RemoveAll(wire => new[] { wire.From, wire.To }
                    .Any(point => degree[point] == 1 && !terminals.Contains(point))) == 0)
            {
                break;
            }
        }

        // Cables point along the path. Entries are where the signal leaves a part into a node (the To end of an incoming
        // part, and the start pin); exits are where it enters the next part (the From end of an outgoing part, and the
        // other pin). For every entry and exit of one node, each cable on the shortest path between them (BFS over the
        // node's kept cables) runs from the entry toward the exit; a cable keeps the first direction it gets. Cables on
        // no such path keep their own direction.
        var entries = flows.Select(flow => flow.To).Append(start).Distinct().ToList();
        var exits = flows.Select(flow => flow.From).Append(end).Distinct().ToList();
        var directions = new Dictionary<ElectricalConnection, (ConnectionPoint From, ConnectionPoint To)>();
        foreach (var entry in entries)
        {
            foreach (var exit in exits.Where(exit => ReferenceEquals(network.Nodes[exit], network.Nodes[entry])))
            {
                var previous = new Dictionary<ConnectionPoint, ElectricalConnection?> { [entry] = null };
                var queue = new Queue<ConnectionPoint>([entry]);
                while (!previous.ContainsKey(exit) && queue.TryDequeue(out var point))
                {
                    foreach (var wire in wires)
                    {
                        var next = wire.From == point ? wire.To : wire.To == point ? wire.From : null;
                        if (next != null && previous.TryAdd(next, wire))
                        {
                            queue.Enqueue(next);
                        }
                    }
                }
                var current = exit;
                while (previous.TryGetValue(current, out var wire) && wire is not null)
                {
                    var from = wire.From == current ? wire.To : wire.From;
                    directions.TryAdd(wire, (from, current));
                    current = from;
                }
            }
        }
        foreach (var wire in wires)
        {
            var signal = signals[network.Nodes[wire.From]];
            var (from, to) = directions.GetValueOrDefault(wire, (wire.From, wire.To));
            flows.Add(new SignalFlow(wire, from, to, signal, signal));
        }

        return (terminals.Concat(wires.SelectMany(wire => new[] { wire.From, wire.To })).Distinct()
            .ToDictionary(point => point, point => new PointSignal(signals[network.Nodes[point]])), flows);
    }

    /// <summary>
    /// The voltage a source gives across a load.
    /// </summary>
    private static Complex Divide(Complex voltage, Complex sourceImpedance, Complex load) =>
        IsZero(sourceImpedance + load) ? Complex.Zero : voltage * load / (sourceImpedance + load);

    /// <summary>
    /// Sources joined in one node, combined into one (Millman): weighted by their admittance. Sources with no impedance
    /// decide alone; after merging cables into nodes only a coil with no valid impedance is such a source.
    /// </summary>
    private static (Complex Voltage, Complex Impedance) CombineSources(List<(Complex Voltage, Complex Impedance)> sources)
    {
        var shorted = sources.Where(source => IsZero(source.Impedance)).ToArray();
        if (shorted.Length > 0)
        {
            return (shorted.Aggregate(Complex.Zero, (sum, source) => sum + source.Voltage) / shorted.Length, Complex.Zero);
        }
        var admittance = sources.Aggregate(Complex.Zero, (sum, source) => sum + Complex.One / source.Impedance);
        var current = sources.Aggregate(Complex.Zero, (sum, source) => sum + source.Voltage / source.Impedance);
        return (current / admittance, Complex.One / admittance);
    }

    /// <summary>
    /// Impedances in parallel; null when there are none, zero when any of them is zero.
    /// </summary>
    private static Complex? Parallel(IEnumerable<Complex> impedances)
    {
        var all = impedances.ToArray();
        return all.Length == 0 ? null
            : all.Any(IsZero) ? Complex.Zero
            : Complex.One / all.Aggregate(Complex.Zero, (total, impedance) => total + Complex.One / impedance);
    }

    private static bool IsZero(Complex value) => value.Magnitude < 1e-9;
}
