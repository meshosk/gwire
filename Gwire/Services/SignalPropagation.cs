using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using System.Numerics;

namespace Gwire.Services;

/// <summary>
/// One connection reached by a coil's signal, oriented in the direction the signal spreads.
/// For <see cref="SignalRole.Level"/> Start is the level entering at From and End the level leaving at To; for
/// <see cref="SignalRole.Taken"/> both are what the side branch takes from the output; a return connection carries no level.
/// </summary>
internal readonly record struct SignalFlow(
    ElectricalConnection Connection, ConnectionPoint From, ConnectionPoint To, SignalSpectrum Start, SignalSpectrum End,
    SignalRole Role);

/// <summary>
/// Spreads one coil's signal point by point from its Signal point (Point1) to its own
/// Ground point (Point2) in three bands. Each step divides against the impedance from its
/// output to Ground, so the level of a point is what the circuit after it leaves there.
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
    /// When the loop contains an <see cref="OutputPair"/>, only the connections on the way from the Signal point to an
    /// output keep their level (the main path). Every other branch hanging on a main path point is a side branch: all
    /// of it, up to Ground, carries how much it lowers the output (the level at that point with the branch ÷ without it).
    /// </summary>
    public static (IReadOnlyDictionary<ConnectionPoint, PointSignal> PointSignals, IReadOnlyList<SignalFlow> Flows) Calculate(
        CoilPair coil, SignalNetwork network, IReadOnlyList<(ConnectionPoint From, ConnectionPoint To)> paths)
    {
        // Orient the coil's loop from Signal to Ground; every point is visited after all
        // points that feed it.
        var rank = SignalPathOrientation.Rank(coil.Point1, coil.Point2, paths);
        var loopPairs = paths.ToHashSet();
        var outgoing = rank.Keys.ToDictionary(point => point, _ => new List<(ElectricalConnection Connection, ConnectionPoint To)>());
        foreach (var connection in network.Connections.Where(connection => !ReferenceEquals(connection.Pair, coil)
            && (loopPairs.Contains((connection.From, connection.To)) || loopPairs.Contains((connection.To, connection.From)))))
        {
            var (from, to) = rank[connection.From] < rank[connection.To]
                ? (connection.From, connection.To) : (connection.To, connection.From);
            outgoing[from].Add((connection, to));
        }
        var order = rank.OrderBy(entry => entry.Value).Select(entry => entry.Key).ToArray();

        var bands = SignalSpectrum.Frequencies.Count;
        var afters = SignalSpectrum.Frequencies.Select(frequency => GetImpedancesAfter(order, outgoing, frequency)).ToArray();
        // Being wired to Ground does not depend on frequency.
        var returnPoints = order.Where(point => !ReferenceEquals(point, coil.Point1) && IsZero(afters[0][point])).ToHashSet();
        var mainPoints = GetMainPoints(order, outgoing, returnPoints);
        var sideRoots = mainPoints is null ? [] : outgoing
            .Where(entry => mainPoints.Contains(entry.Key))
            .SelectMany(entry => entry.Value
                .Where(branch => !IsMain(branch.Connection, branch.To, mainPoints))
                .Select(branch => (Point: entry.Key, branch.Connection)))
            .ToArray();

        var levels = order.ToDictionary(point => point, _ => new Complex[bands]);
        var taken = sideRoots.ToDictionary(root => root.Connection, _ => new Complex[bands], ReferenceEqualityComparer.Instance);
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
        var sourceSign = reversed ? -1 : 1;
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
            // Impedance of the circuit before each point as the point sees it, with the other
            // branches of the points before it in parallel; used only for side branches.
            var theveninAdmittance = order.ToDictionary(point => point, _ => Complex.Zero);
            var theveninShorted = new HashSet<ConnectionPoint>();
            var thevenin = new Dictionary<ConnectionPoint, Complex>();
            foreach (var point in order)
            {
                if (returnPoints.Contains(point))
                {
                    continue;
                }

                Complex before;
                if (ReferenceEquals(point, coil.Point1))
                {
                    before = coil.GetImpedance(frequency) ?? Complex.Zero;
                    thevenin[point] = before;
                    var total = before + after[point];
                    levels[point][band] = IsZero(total) ? Complex.Zero : sourceSign * after[point] / total;
                }
                else
                {
                    thevenin[point] = theveninShorted.Contains(point) || IsZero(theveninAdmittance[point])
                        ? Complex.Zero : Complex.One / theveninAdmittance[point];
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

                    var others = Parallel(branches.Where(other => !ReferenceEquals(other.Connection, connection)).Select(BranchImpedance));
                    var theveninOutput = (others is { } impedance ? Parallel([thevenin[point], impedance])!.Value : thevenin[point])
                        + ImpedanceOf(connection);
                    if (IsZero(theveninOutput))
                    {
                        theveninShorted.Add(to);
                    }
                    else
                    {
                        theveninAdmittance[to] += Complex.One / theveninOutput;
                    }
                }
            }

            // A side branch lowers its point from Z_without ÷ (Z_th + Z_without) to Z_after ÷ (Z_th + Z_after),
            // and the output after that point by the same ratio.
            foreach (var (point, connection) in sideRoots)
            {
                var without = Parallel(outgoing[point].Where(other => !ReferenceEquals(other.Connection, connection)).Select(BranchImpedance));
                var source = thevenin[point];
                var denominator = (source + after[point]) * (without ?? Complex.Zero);
                taken[connection][band] = without is null || IsZero(without.Value) ? Complex.One
                    : IsZero(denominator) ? Complex.Zero
                    : after[point] * (source + without.Value) / denominator;
            }
        }

        static SignalSpectrum ToSpectrum(Complex[] phasors) => SignalSpectrum.FromPhasors(phasors[0], phasors[1], phasors[2]);

        // Every connection and point of a side branch, up to Ground, carries what the branch takes; where
        // branches meet, the one that takes most.
        var sideFlows = new Dictionary<ElectricalConnection, SignalSpectrum>(ReferenceEqualityComparer.Instance);
        var sidePoints = new Dictionary<ConnectionPoint, SignalSpectrum>();
        foreach (var (_, root) in sideRoots)
        {
            var spectrum = ToSpectrum(taken[root]);
            var pending = new Stack<(ElectricalConnection Connection, ConnectionPoint To)>();
            pending.Push((root, flows[root].To));
            while (pending.TryPop(out var branch))
            {
                if (sideFlows.TryGetValue(branch.Connection, out var existing) && existing.Level <= spectrum.Level)
                {
                    continue;
                }
                sideFlows[branch.Connection] = spectrum;
                if (!sidePoints.TryGetValue(branch.To, out var pointSpectrum) || spectrum.Level < pointSpectrum.Level)
                {
                    sidePoints[branch.To] = spectrum;
                }
                if (!returnPoints.Contains(branch.To))
                {
                    foreach (var next in outgoing[branch.To])
                    {
                        pending.Push(next);
                    }
                }
            }
        }

        var pointSignals = new Dictionary<ConnectionPoint, PointSignal>();
        foreach (var point in order)
        {
            pointSignals[point] = sidePoints.TryGetValue(point, out var sideSpectrum)
                ? new PointSignal(SignalRole.Taken, sideSpectrum)
                : returnPoints.Contains(point) ? new PointSignal(SignalRole.Return, default)
                : new PointSignal(SignalRole.Level, ToSpectrum(levels[point]));
        }
        return (pointSignals, flows.Select(entry =>
        {
            var (from, to, start, end) = entry.Value;
            return returnPoints.Contains(from)
                ? new SignalFlow(entry.Key, from, to, default, default, SignalRole.Return)
                : sideFlows.TryGetValue(entry.Key, out var sideSpectrum)
                ? new SignalFlow(entry.Key, from, to, sideSpectrum, sideSpectrum, SignalRole.Taken)
                : new SignalFlow(entry.Key, from, to, ToSpectrum(start), ToSpectrum(end), SignalRole.Level);
        }).ToList());
    }

    /// <summary>
    /// Points on the way from the Signal point to the Signal point of an <see cref="OutputPair"/> in the loop, or null
    /// when the loop has no output.
    /// </summary>
    private static HashSet<ConnectionPoint>? GetMainPoints(ConnectionPoint[] order,
        Dictionary<ConnectionPoint, List<(ElectricalConnection Connection, ConnectionPoint To)>> outgoing,
        HashSet<ConnectionPoint> returnPoints)
    {
        var outputs = outgoing.Values.SelectMany(branches => branches)
            .Select(branch => branch.Connection.Pair).OfType<OutputPair>().Select(output => output.Point1).ToHashSet();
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
