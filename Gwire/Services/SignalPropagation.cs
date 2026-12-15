using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using System.Numerics;

namespace Gwire.Services;

/// <summary>
/// One connection reached by a coil's signal, oriented in the direction the signal spreads.
/// For <see cref="SignalRole.Level"/> Start is the level entering at From and End the level leaving at To; on a side
/// branch (<see cref="SignalRole.Diverted"/>) and on the way back to Ground (<see cref="SignalRole.Return"/>) both are
/// what flows through the connection.
/// </summary>
internal readonly record struct SignalFlow(
    ElectricalConnection Connection, ConnectionPoint From, ConnectionPoint To, SignalSpectrum Start, SignalSpectrum End,
    SignalRole Role);

/// <summary>
/// Spreads one coil's signal point by point from its Signal point (Point1) to its own
/// Ground point (Point2) in three bands. Each step divides against the impedance from its
/// output to Ground, so the level of a point is what the circuit after it leaves there.
/// Points connected on one spot are one node of the calculation and share its value.
/// </summary>
internal static class SignalPropagation
{
    /// <summary>
    /// The Signal point starts at Z_after ÷ (Z_coil + Z_after). A wire changes nothing. A part
    /// passes <see cref="ElectricalConnection.GetTransfer"/>: Z_after(To) ÷ (Z_part + Z_after(To)).
    /// A fork gives every branch the full level of its point. A join averages the incoming
    /// branches weighted by their admittance 1 ÷ (Z_before + Z_part). Points wired to Ground
    /// (Z_after = 0) form the return path: a part that ends there keeps its input level, and
    /// connections between them carry no level. Dead ends are ignored.
    /// When the loop contains an <see cref="OutputPair"/>, the connections on the way from the Signal point to an
    /// output are the main path and are spread forward only: each point sees the circuit before it as a source and only
    /// the main path after it, so a value changes only on a part (Z_main(To) ÷ (Z_part + Z_main(To)), parallel parts
    /// to the same spot as one impedance) and at a point where side branches hang, which take the difference between the level without them and with them. Side
    /// branches and the way back to Ground carry what flows into them: forks split by admittance, joins add up.
    /// A coil that faces an output backwards (the loop from its Point1 reaches the output's Ground before its Signal) is
    /// spread from its Point2 to its Point1 with the opposite sign, so the output gets its voltage, not a reversed one.
    /// </summary>
    public static (IReadOnlyDictionary<ConnectionPoint, PointSignal> PointSignals, IReadOnlyList<SignalFlow> Flows) Calculate(
        CoilPair coil, SignalNetwork network, IReadOnlyList<(ConnectionPoint From, ConnectionPoint To)> paths) =>
        Calculate(coil, network, paths, false);

    private static (IReadOnlyDictionary<ConnectionPoint, PointSignal> PointSignals, IReadOnlyList<SignalFlow> Flows) Calculate(
        CoilPair coil, SignalNetwork network, IReadOnlyList<(ConnectionPoint From, ConnectionPoint To)> paths, bool swapped)
    {
        // Points connected on one spot are one node of the calculation; each spot is represented by one of its points.
        var spots = GetSpots(paths);
        var source = spots[swapped ? coil.Point2 : coil.Point1];
        var ground = spots[swapped ? coil.Point1 : coil.Point2];
        if (ReferenceEquals(source, ground))
        {
            return (new Dictionary<ConnectionPoint, PointSignal>(), Array.Empty<SignalFlow>());
        }

        // Orient the coil's loop from Signal to Ground; every spot is visited after all
        // spots that feed it.
        var rank = SignalPathOrientation.Rank(source, ground, paths
            .Select(path => (From: spots[path.From], To: spots[path.To]))
            .Where(path => !ReferenceEquals(path.From, path.To))
            .Distinct()
            .ToList());
        var loopPairs = paths.ToHashSet();
        var outgoing = rank.Keys.ToDictionary(point => point, _ => new List<(ElectricalConnection Connection, ConnectionPoint To)>());
        foreach (var connection in network.Connections.Where(connection => !ReferenceEquals(connection.Pair, coil)
            && (loopPairs.Contains((connection.From, connection.To)) || loopPairs.Contains((connection.To, connection.From)))))
        {
            var (from, to) = (spots[connection.From], spots[connection.To]);
            // A connection within one spot carries nothing.
            if (ReferenceEquals(from, to))
            {
                continue;
            }
            if (rank[from] > rank[to])
            {
                (from, to) = (to, from);
            }
            outgoing[from].Add((connection, to));
        }
        if (!swapped && outgoing.Values.SelectMany(branches => branches).Select(branch => branch.Connection.Pair)
            .OfType<OutputPair>().Any(output => rank[spots[output.Point2]] < rank[spots[output.Point1]]))
        {
            return Calculate(coil, network, paths, true);
        }
        var order = rank.OrderBy(entry => entry.Value).Select(entry => entry.Key).ToArray();

        var bands = SignalSpectrum.Frequencies.Count;
        var afters = SignalSpectrum.Frequencies.Select(frequency => GetImpedancesAfter(order, outgoing, frequency)).ToArray();
        // Being wired to Ground does not depend on frequency.
        var returnPoints = order.Where(point => !ReferenceEquals(point, source) && IsZero(afters[0][point])).ToHashSet();
        var mainPoints = GetMainPoints(order, outgoing, returnPoints, spots);
        // A coil is heard only through an output: its signal must pass an output from the output's Signal to its
        // Ground. Without an output in the loop, or when the Signal spot reaches no output without passing a point
        // wired to Ground, it gives the output nothing and is not heard.
        if (mainPoints is null || !mainPoints.Contains(source))
        {
            return (new Dictionary<ConnectionPoint, PointSignal>(), Array.Empty<SignalFlow>());
        }
        var sideRoots = mainPoints is null ? [] : outgoing
            .Where(entry => mainPoints.Contains(entry.Key))
            .SelectMany(entry => entry.Value
                .Where(branch => !IsMain(branch.Connection, branch.To, mainPoints))
                .Select(branch => (Point: entry.Key, branch.Connection)))
            .ToArray();
        var sideRootConnections = new HashSet<ElectricalConnection>(sideRoots.Select(root => root.Connection), ReferenceEqualityComparer.Instance);
        var sidePoints = mainPoints is null ? [] : order
            .Where(point => !mainPoints.Contains(point) && !returnPoints.Contains(point)).ToHashSet();
        // Impedance from each point to Ground along the main path only, without side branches.
        var mainOutgoing = outgoing.ToDictionary(entry => entry.Key, entry => entry.Value
            .Where(branch => !sideRootConnections.Contains(branch.Connection)).ToList());
        var mainAfters = SignalSpectrum.Frequencies.Select(frequency => GetImpedancesAfter(order, mainOutgoing, frequency)).ToArray();
        // Side branches and the way back to Ground carry what flows into them.
        var carried = order.ToDictionary(point => point, _ => new Complex[bands]);

        var levels = order.ToDictionary(point => point, _ => new Complex[bands]);
        var diverted = new Dictionary<ElectricalConnection, Complex[]>(ReferenceEqualityComparer.Instance);
        foreach (var (_, root) in sideRoots)
        {
            diverted[root] = new Complex[bands];
        }
        var flows = new Dictionary<ElectricalConnection, (ConnectionPoint From, ConnectionPoint To, Complex[] Start, Complex[] End)>(
            ReferenceEqualityComparer.Instance);
        foreach (var (from, branches) in outgoing)
        {
            foreach (var (connection, to) in branches)
            {
                flows[connection] = (from, to, new Complex[bands], new Complex[bands]);
            }
        }

        var reversed = (coil.Winding == CoilWindingDirection.CW) ^ (coil.Polarity == CoilPolarity.South);
        var sourceSign = reversed ^ swapped ? -1 : 1;
        for (var band = 0; band < bands; band++)
        {
            var frequency = SignalSpectrum.Frequencies[band];
            var after = afters[band];
            Complex ImpedanceOf(ElectricalConnection connection) => connection.GetImpedance(frequency) ?? Complex.Zero;
            Complex BranchImpedance((ElectricalConnection Connection, ConnectionPoint To) branch) =>
                ImpedanceOf(branch.Connection) + after[branch.To];

            // Incoming branches of each point: the sum of their admittances 1 / (Z_before + Z_part)
            // and of their levels weighted by it; branches with no impedance are kept apart.
            var incomingAdmittance = order.ToDictionary(point => point, _ => Complex.Zero);
            var weightedLevel = order.ToDictionary(point => point, _ => Complex.Zero);
            var shortedLevel = order.ToDictionary(point => point, _ => (Sum: Complex.Zero, Count: 0));
            foreach (var point in order)
            {
                if (returnPoints.Contains(point))
                {
                    continue;
                }

                Complex before;
                if (ReferenceEquals(point, source))
                {
                    before = coil.GetImpedance(frequency) ?? Complex.Zero;
                    var total = before + after[point];
                    levels[point][band] = IsZero(total) ? Complex.Zero : sourceSign * after[point] / total;
                }
                else
                {
                    if (shortedLevel[point].Count > 0)
                    {
                        before = Complex.Zero;
                        levels[point][band] = shortedLevel[point].Sum / shortedLevel[point].Count;
                    }
                    else if (!IsZero(incomingAdmittance[point]))
                    {
                        before = Complex.One / incomingAdmittance[point];
                        levels[point][band] = weightedLevel[point] / incomingAdmittance[point];
                    }
                    else
                    {
                        before = Complex.Zero;
                    }
                }

                var branches = outgoing[point];
                foreach (var branch in branches)
                {
                    var (connection, to) = branch;
                    var flow = flows[connection];
                    flow.Start[band] = levels[point][band];
                    flow.End[band] = returnPoints.Contains(to)
                        ? flow.Start[band]
                        : flow.Start[band] * connection.GetTransfer(frequency, after[to]);

                    var output = before + ImpedanceOf(connection);
                    if (IsZero(output))
                    {
                        shortedLevel[to] = (shortedLevel[to].Sum + flow.End[band], shortedLevel[to].Count + 1);
                    }
                    else
                    {
                        incomingAdmittance[to] += Complex.One / output;
                        weightedLevel[to] += flow.End[band] / output;
                    }

                }
            }

            // Main path, forward only: each point sees the circuit before it as a source (voltage and impedance) and
            // only the main path after it. A part lowers the level by Z_main(To) ÷ (Z_part + Z_main(To)); the side
            // branches of a point take there the difference between the level without them and with them, split by
            // admittance, and the source passed on includes them.
            if (mainPoints is not null)
            {
                var mainAfter = mainAfters[band];
                var sources = order.ToDictionary(point => point, _ => new List<(Complex Voltage, Complex Impedance)>());
                sources[source].Add((sourceSign, coil.GetImpedance(frequency) ?? Complex.Zero));
                foreach (var point in order.Where(mainPoints.Contains))
                {
                    var (voltage, impedance) = CombineSources(sources[point]);
                    var sides = outgoing[point].Where(branch => sideRootConnections.Contains(branch.Connection)).ToArray();
                    var sideImpedances = sides.Select(BranchImpedance).ToArray();
                    var sideImpedance = Parallel(sideImpedances);
                    var load = sideImpedance is { } side ? Parallel([mainAfter[point], side])!.Value : mainAfter[point];
                    var without = Divide(voltage, impedance, mainAfter[point]);
                    levels[point][band] = Divide(voltage, impedance, load);
                    var shares = GetShares(sideImpedances);
                    for (var index = 0; index < sides.Length; index++)
                    {
                        diverted[sides[index].Connection][band] = (without - levels[point][band]) * shares[index];
                    }

                    var (passedVoltage, passedImpedance) = sideImpedance is { } sideLoad
                        ? (Divide(voltage, impedance, sideLoad), Parallel([impedance, sideLoad])!.Value)
                        : (voltage, impedance);
                    // Parallel parts to the same spot act as one impedance.
                    foreach (var group in mainOutgoing[point].GroupBy(branch => branch.To))
                    {
                        var to = group.Key;
                        var groupImpedance = Parallel(group.Select(branch => ImpedanceOf(branch.Connection)))!.Value;
                        var end = returnPoints.Contains(to)
                            ? levels[point][band]
                            : levels[point][band] * ElectricalConnection.GetTransfer(groupImpedance, mainAfter[to]);
                        foreach (var (connection, _) in group)
                        {
                            var flow = flows[connection];
                            flow.Start[band] = levels[point][band];
                            flow.End[band] = end;
                        }
                        sources[to].Add((passedVoltage, passedImpedance + groupImpedance));
                    }
                }
            }

            // Side branches and the way back to Ground carry what flows into them, like currents: a branch from the
            // main path carries what it diverts, a part that ends on Ground its level; a fork splits by admittance,
            // a join adds up.
            var inflow = order.ToDictionary(point => point, _ => Complex.Zero);
            foreach (var point in order)
            {
                var branches = outgoing[point];
                if (returnPoints.Contains(point) || sidePoints.Contains(point))
                {
                    carried[point][band] = inflow[point];
                    var shares = GetShares(branches.Select(BranchImpedance).ToArray());
                    for (var index = 0; index < branches.Count; index++)
                    {
                        var (connection, to) = branches[index];
                        var flow = flows[connection];
                        flow.Start[band] = flow.End[band] = inflow[point] * shares[index];
                        inflow[to] += flow.End[band];
                    }
                    continue;
                }
                foreach (var (connection, to) in branches)
                {
                    var flow = flows[connection];
                    if (sideRootConnections.Contains(connection))
                    {
                        flow.Start[band] = flow.End[band] = diverted[connection][band];
                        inflow[to] += flow.End[band];
                    }
                    else if (returnPoints.Contains(to))
                    {
                        inflow[to] += flow.End[band];
                    }
                }
            }
        }

        static SignalSpectrum ToSpectrum(Complex[] phasors) => SignalSpectrum.FromPhasors(phasors[0], phasors[1], phasors[2]);

        // A point off Ground that is fed only from Ground (or from such points) carries no signal: the branch only joins
        // points of the return path. It and its connections are left out.
        var dead = new HashSet<ConnectionPoint>();
        foreach (var point in order.Where(point => !ReferenceEquals(point, source) && !returnPoints.Contains(point)))
        {
            if (outgoing.Where(entry => entry.Value.Any(branch => ReferenceEquals(branch.To, point)))
                .All(entry => returnPoints.Contains(entry.Key) || dead.Contains(entry.Key)))
            {
                dead.Add(point);
            }
        }

        var spotSignals = order.Where(point => !dead.Contains(point)).ToDictionary(point => point, point =>
            sidePoints.Contains(point) ? new PointSignal(SignalRole.Diverted, ToSpectrum(carried[point]))
            : returnPoints.Contains(point) ? new PointSignal(SignalRole.Return, ToSpectrum(carried[point]))
            : new PointSignal(SignalRole.Level, ToSpectrum(levels[point])));
        return (spots.Where(entry => !dead.Contains(entry.Value)).ToDictionary(entry => entry.Key, entry => spotSignals[entry.Value]),
            flows.Where(entry => !dead.Contains(entry.Value.From) && !dead.Contains(entry.Value.To)).Select(entry =>
        {
            var (from, to, start, end) = entry.Value;
            var role = returnPoints.Contains(from) ? SignalRole.Return
                : sidePoints.Contains(from) || sideRootConnections.Contains(entry.Key) ? SignalRole.Diverted
                : SignalRole.Level;
            // Drawn between the connection's own points, in the direction of its spots.
            var connection = entry.Key;
            var (pointFrom, pointTo) = ReferenceEquals(spots[connection.From], from)
                ? (connection.From, connection.To) : (connection.To, connection.From);
            return new SignalFlow(connection, pointFrom, pointTo, ToSpectrum(start), ToSpectrum(end), role);
        }).ToList());
    }

    /// <summary>
    /// The voltage a source gives across a load.
    /// </summary>
    private static Complex Divide(Complex voltage, Complex sourceImpedance, Complex load) =>
        IsZero(sourceImpedance + load) ? Complex.Zero : voltage * load / (sourceImpedance + load);

    /// <summary>
    /// Sources joined in one point, combined into one (Millman); sources with no impedance decide alone.
    /// </summary>
    private static (Complex Voltage, Complex Impedance) CombineSources(List<(Complex Voltage, Complex Impedance)> sources)
    {
        var shorted = sources.Where(source => IsZero(source.Impedance)).ToArray();
        if (shorted.Length > 0)
        {
            return (shorted.Aggregate(Complex.Zero, (sum, source) => sum + source.Voltage) / shorted.Length, Complex.Zero);
        }
        if (sources.Count == 0)
        {
            return (Complex.Zero, Complex.Zero);
        }
        var admittance = sources.Aggregate(Complex.Zero, (sum, source) => sum + Complex.One / source.Impedance);
        var current = sources.Aggregate(Complex.Zero, (sum, source) => sum + source.Voltage / source.Impedance);
        return (current / admittance, Complex.One / admittance);
    }

    /// <summary>
    /// How a fork splits what flows into it: by the admittance of its branches; branches with no impedance share
    /// everything equally.
    /// </summary>
    private static Complex[] GetShares(Complex[] impedances)
    {
        var shorted = impedances.Count(IsZero);
        if (shorted > 0)
        {
            return impedances.Select(impedance => IsZero(impedance) ? new Complex(1d / shorted, 0) : Complex.Zero).ToArray();
        }
        var total = impedances.Aggregate(Complex.Zero, (sum, impedance) => sum + Complex.One / impedance);
        return IsZero(total)
            ? impedances.Select(_ => new Complex(1d / impedances.Length, 0)).ToArray()
            : impedances.Select(impedance => Complex.One / impedance / total).ToArray();
    }

    /// <summary>
    /// Each loop point mapped to the point that represents its spot: the point and the points connected on it.
    /// </summary>
    private static Dictionary<ConnectionPoint, ConnectionPoint> GetSpots(
        IReadOnlyList<(ConnectionPoint From, ConnectionPoint To)> paths)
    {
        var points = paths.SelectMany(path => new[] { path.From, path.To }).ToHashSet();
        var spots = new Dictionary<ConnectionPoint, ConnectionPoint>();
        foreach (var point in points.Where(point => !spots.ContainsKey(point)))
        {
            spots[point] = point;
            var pending = new Stack<ConnectionPoint>([point]);
            while (pending.TryPop(out var current))
            {
                foreach (var connected in current.ConnectionPoints.Where(points.Contains))
                {
                    if (spots.TryAdd(connected, point))
                    {
                        pending.Push(connected);
                    }
                }
            }
        }
        return spots;
    }

    /// <summary>
    /// Spots on the way from the Signal spot to the Signal spot of an <see cref="OutputPair"/> in the loop, or null
    /// when the loop has no output.
    /// </summary>
    private static HashSet<ConnectionPoint>? GetMainPoints(ConnectionPoint[] order,
        Dictionary<ConnectionPoint, List<(ElectricalConnection Connection, ConnectionPoint To)>> outgoing,
        HashSet<ConnectionPoint> returnPoints, Dictionary<ConnectionPoint, ConnectionPoint> spots)
    {
        var outputs = outgoing.Values.SelectMany(branches => branches)
            .Select(branch => branch.Connection.Pair).OfType<OutputPair>().Select(output => spots[output.Point1]).ToHashSet();
        if (outputs.Count == 0)
        {
            return null;
        }

        var main = new HashSet<ConnectionPoint>();
        foreach (var point in order.Reverse())
        {
            if (!returnPoints.Contains(point)
                && (outputs.Contains(point) || outgoing[point].Any(branch => main.Contains(branch.To))))
            {
                main.Add(point);
            }
        }
        return main;
    }

    /// <summary>
    /// A connection from a main path point stays on the main path when it leads to another main path point or is the output itself.
    /// </summary>
    private static bool IsMain(ElectricalConnection connection, ConnectionPoint to, HashSet<ConnectionPoint> mainPoints) =>
        mainPoints.Contains(to) || connection.Pair is OutputPair;

    /// <summary>
    /// Impedance from each point to Ground along the loop, from Ground backwards: parts in
    /// series add up, branches combine in parallel, and a branch with no impedance shorts the rest.
    /// </summary>
    private static Dictionary<ConnectionPoint, Complex> GetImpedancesAfter(ConnectionPoint[] order,
        Dictionary<ConnectionPoint, List<(ElectricalConnection Connection, ConnectionPoint To)>> outgoing, double frequency)
    {
        var after = new Dictionary<ConnectionPoint, Complex>();
        foreach (var point in order.Reverse())
        {
            after[point] = Parallel(outgoing[point]
                .Select(branch => (branch.Connection.GetImpedance(frequency) ?? Complex.Zero) + after[branch.To])) ?? Complex.Zero;
        }
        return after;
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
