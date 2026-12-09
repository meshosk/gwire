using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using System.Numerics;

namespace Gwire.Services;

/// <summary>
/// One connection reached by a coil's signal, oriented in the direction the signal spreads.
/// Start is the level entering at From, End the level leaving at To. A return connection lies
/// on the coil's way back to its Ground and carries no level.
/// </summary>
internal readonly record struct SignalFlow(
    ElectricalConnection Connection, ConnectionPoint From, ConnectionPoint To, SignalSpectrum Start, SignalSpectrum End,
    bool IsReturn);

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
    /// </summary>
    public static (IReadOnlyDictionary<ConnectionPoint, SignalSpectrum> PointLevels, IReadOnlyList<SignalFlow> Flows) Calculate(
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

        var levels = order.ToDictionary(point => point, _ => new Complex[bands]);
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
                if (ReferenceEquals(point, coil.Point1))
                {
                    before = coil.GetImpedance(frequency) ?? Complex.Zero;
                    var total = before + after[point];
                    levels[point][band] = IsZero(total) ? Complex.Zero : sourceSign * after[point] / total;
                }
                else if (shortedLevel[point].Count > 0)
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

                foreach (var (connection, to) in outgoing[point])
                {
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
        }

        static SignalSpectrum ToSpectrum(Complex[] phasors) => SignalSpectrum.FromPhasors(phasors[0], phasors[1], phasors[2]);
        return (levels.Where(entry => !returnPoints.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => ToSpectrum(entry.Value)),
            flows.Select(entry => new SignalFlow(entry.Key, entry.Value.From, entry.Value.To,
                ToSpectrum(entry.Value.Start), ToSpectrum(entry.Value.End), returnPoints.Contains(entry.Value.From))).ToList());
    }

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
            var branchImpedances = outgoing[point]
                .Select(branch => (branch.Connection.GetImpedance(frequency) ?? Complex.Zero) + after[branch.To]).ToArray();
            after[point] = branchImpedances.Length == 0 || branchImpedances.Any(IsZero)
                ? Complex.Zero
                : Complex.One / branchImpedances.Aggregate(Complex.Zero, (total, impedance) => total + Complex.One / impedance);
        }
        return after;
    }

    private static bool IsZero(Complex value) => value.Magnitude < 1e-9;
}
