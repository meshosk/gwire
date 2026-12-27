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
    /// Winding × Polarity, flipped when the start pin is Point2. The levels of all loop nodes are solved together: in
    /// every node the currents in and out are equal, with the coil as a source in series with its impedance. They are
    /// measured from the Ground pin of the output the signal goes through; that node and everything the signal reaches
    /// only through it is silent. A part changes the signal only at its output; routes that join in a node share the
    /// node's level. A cable never changes the signal; it shows the value of its node. Only cables between the node's
    /// terminals (where loop parts attach, the start pin, the other pin) are kept; a cable on the shortest path from
    /// where the signal enters the node to where it leaves points along that path.
    /// </summary>
    public static (IReadOnlyDictionary<ConnectionPoint, PointSignal> PointSignals, IReadOnlyList<SignalFlow> Flows) Calculate(
        CoilPair coil, ConnectionPoint start, OutputPair output, SignalNetwork network,
        IReadOnlyList<(ConnectionPoint From, ConnectionPoint To)> paths)
    {
        var end = ReferenceEquals(start, coil.Point1) ? coil.Point2 : coil.Point1;
        var source = network.Nodes[start];
        var ground = network.Nodes[end];
        var outputGround = network.Nodes[output.Point2];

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

        // The nodes the signal reaches without going through the output's Ground pin; the others are silent.
        var heard = new HashSet<ConnectionPoint> { source };
        var pending = new Queue<ConnectionPoint>([source]);
        while (pending.TryDequeue(out var node))
        {
            foreach (var (from, to) in paths)
            {
                var next = ReferenceEquals(from, node) ? to : ReferenceEquals(to, node) ? from : null;
                if (next != null && !ReferenceEquals(next, outputGround) && heard.Add(next))
                {
                    pending.Enqueue(next);
                }
            }
        }

        // The nodes with an unknown level: the equations hold the coil's other pin at 0.
        var indexes = order.Where(node => !ReferenceEquals(node, ground)).Select((node, index) => (node, index))
            .ToDictionary(entry => entry.node, entry => entry.index);
        var bands = SignalSpectrum.Frequencies.Count;
        var levels = order.ToDictionary(node => node, _ => new Complex[bands]);
        var reversed = (coil.Winding == CoilWindingDirection.CW) ^ (coil.Polarity == CoilPolarity.South)
            ^ ReferenceEquals(start, coil.Point2);
        var sign = reversed ? -1 : 1;
        for (var band = 0; band < bands; band++)
        {
            var frequency = SignalSpectrum.Frequencies[band];
            // One equation per unknown node: the currents through its parts add up to the current from the coil, which is
            // in the last column.
            var equations = new Complex[indexes.Count, indexes.Count + 1];
            foreach (var (from, branches) in outgoing)
            {
                foreach (var (connection, to) in branches)
                {
                    // The other pin is last in the order, so no part leaves it.
                    var admittance = Complex.One / (connection.GetImpedance(frequency) ?? Complex.Zero);
                    var row = indexes[from];
                    equations[row, row] += admittance;
                    if (indexes.TryGetValue(to, out var column))
                    {
                        equations[column, column] += admittance;
                        equations[row, column] -= admittance;
                        equations[column, row] -= admittance;
                    }
                }
            }

            var startRow = indexes[source];
            var coilImpedance = coil.GetImpedance(frequency) ?? Complex.Zero;
            if (IsZero(coilImpedance))
            {
                // A coil with no valid impedance holds its start node at the full signal.
                for (var column = 0; column < indexes.Count; column++)
                {
                    equations[startRow, column] = Complex.Zero;
                }
                equations[startRow, startRow] = Complex.One;
                equations[startRow, indexes.Count] = sign;
            }
            else
            {
                equations[startRow, startRow] += Complex.One / coilImpedance;
                equations[startRow, indexes.Count] = sign / coilImpedance;
            }

            var solution = Solve(equations);
            var reference = indexes.TryGetValue(outputGround, out var groundRow) ? solution[groundRow] : Complex.Zero;
            foreach (var node in heard)
            {
                levels[node][band] = (indexes.TryGetValue(node, out var row) ? solution[row] : Complex.Zero) - reference;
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
    /// Solves linear equations (one per row, the right side in the last column) by Gaussian elimination with partial
    /// pivoting. Changes the array. An unknown the equations do not determine is 0.
    /// </summary>
    private static Complex[] Solve(Complex[,] equations)
    {
        var count = equations.GetLength(0);
        for (var pivot = 0; pivot < count; pivot++)
        {
            var best = pivot;
            for (var row = pivot + 1; row < count; row++)
            {
                if (equations[row, pivot].Magnitude > equations[best, pivot].Magnitude)
                {
                    best = row;
                }
            }
            if (equations[best, pivot] == Complex.Zero)
            {
                continue;
            }
            for (var column = pivot; column <= count; column++)
            {
                (equations[pivot, column], equations[best, column]) = (equations[best, column], equations[pivot, column]);
            }
            for (var row = pivot + 1; row < count; row++)
            {
                var factor = equations[row, pivot] / equations[pivot, pivot];
                for (var column = pivot; column <= count; column++)
                {
                    equations[row, column] -= factor * equations[pivot, column];
                }
            }
        }

        var solution = new Complex[count];
        for (var row = count - 1; row >= 0; row--)
        {
            var value = equations[row, count];
            for (var column = row + 1; column < count; column++)
            {
                value -= equations[row, column] * solution[column];
            }
            solution[row] = equations[row, row] == Complex.Zero ? Complex.Zero : value / equations[row, row];
        }
        return solution;
    }

    private static bool IsZero(Complex value) => value.Magnitude < 1e-9;
}
