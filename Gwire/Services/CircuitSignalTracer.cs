using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;

namespace Gwire.Services;

/// <summary>
/// Shows how each coil's signal spreads from its Signal point to its own Ground point and
/// how the parts on the way shape it. See <see cref="SignalPropagation"/> for the rules.
/// </summary>
public static class CircuitSignalTracer
{
    // Relative to the coil's own signal; anything weaker is silent and has no ribbon width.
    private static readonly double MinimumVisibleLevel = Math.Pow(10, SignalSpectrum.SilentDecibels / 20);

    public static IReadOnlyList<SignalConnection> Trace(Circuit circuit) => TraceWithPoints(circuit).Connections;

    public static SignalTraceResult TraceWithPoints(Circuit circuit)
    {
        var connections = new Dictionary<(ConnectionPoint From, ConnectionPoint To),
            (Dictionary<CoilPair, SignalSpectrum> Start, Dictionary<CoilPair, SignalSpectrum> End)>();
        var reverseFlow = new Dictionary<(ConnectionPoint From, ConnectionPoint To), HashSet<CoilPair>>();
        var roles = new Dictionary<(ConnectionPoint From, ConnectionPoint To), Dictionary<CoilPair, SignalRole>>();
        var pointSignals = new Dictionary<ConnectionPoint, Dictionary<CoilPair, PointSignal>>();
        foreach (var coil in circuit.Parts.OfType<CircuitPart>().SelectMany(part => part.ConnectionPairs).OfType<CoilPair>())
        {
            var network = new SignalNetwork(circuit, coil);
            var paths = SignalPathFinder.FindConnections(coil, network);
            // A coil without a closed loop is not heard.
            if (paths.Count == 0)
            {
                continue;
            }

            var (points, flows) = SignalPropagation.Calculate(coil, network, paths);
            foreach (var (point, signal) in points)
            {
                if (!pointSignals.TryGetValue(point, out var signals))
                {
                    signals = [];
                    pointSignals.Add(point, signals);
                }
                signals[coil] = signal;
            }
            foreach (var flow in flows)
            {
                // A connection with a signal on only one end would be drawn as a narrowing
                // triangle; show only connections that carry a signal on both ends.
                if (flow.Role != SignalRole.Level || IsVisible(flow.Start) && IsVisible(flow.End))
                {
                    AddConnection(connections, reverseFlow, roles, flow, coil,
                        flow.Role == SignalRole.Level && points.TryGetValue(flow.To, out var toSignal)
                            && toSignal.Role == SignalRole.Level ? toSignal.Spectrum : null);
                }
            }
        }

        return new SignalTraceResult(
            connections.Where(connection => roles[connection.Key].Values.Any(role => role != SignalRole.Level)
                    || IsVisible(Combine(connection.Value.Start.Values))
                    && IsVisible(Combine(connection.Value.End.Values)))
                .Select(connection => new SignalConnection(
                    connection.Key.From, connection.Key.To, connection.Value.Start, connection.Value.End)
                {
                    ReverseFlow = reverseFlow[connection.Key],
                    Roles = roles[connection.Key]
                }).ToList(),
            pointSignals.ToDictionary(entry => entry.Key,
                entry => (IReadOnlyDictionary<CoilPair, PointSignal>)entry.Value));
    }

    private static void AddConnection(
        Dictionary<(ConnectionPoint From, ConnectionPoint To),
            (Dictionary<CoilPair, SignalSpectrum> Start, Dictionary<CoilPair, SignalSpectrum> End)> connections,
        Dictionary<(ConnectionPoint From, ConnectionPoint To), HashSet<CoilPair>> reverseFlow,
        Dictionary<(ConnectionPoint From, ConnectionPoint To), Dictionary<CoilPair, SignalRole>> roles,
        SignalFlow flow, CoilPair coil, SignalSpectrum? toLevel)
    {
        var (from, to, start, end) = (flow.From, flow.To, flow.Start, flow.End);
        var reversed = connections.ContainsKey((to, from));
        var key = reversed ? (to, from) : (from, to);
        if (!connections.TryGetValue(key, out var signals))
        {
            signals = (new Dictionary<CoilPair, SignalSpectrum>(), new Dictionary<CoilPair, SignalSpectrum>());
            connections.Add(key, signals);
            reverseFlow.Add(key, []);
            roles.Add(key, []);
        }
        roles[key][coil] = flow.Role;
        if (reversed)
        {
            reverseFlow[key].Add(coil);
            (start, end) = (end, start);
        }
        // Parallel parts between the same two points share one ribbon. On a level each of them starts at the
        // same level, so the ribbon ends at the level of the point they join; on a side branch and on the way
        // back to Ground they carry shares of what flows, so the ribbon carries their sum.
        if (signals.Start.ContainsKey(coil))
        {
            if (flow.Role != SignalRole.Level)
            {
                signals.Start[coil] = signals.Start[coil].Combine(start);
                signals.End[coil] = signals.End[coil].Combine(end);
            }
            else if (toLevel is { } level)
            {
                if (reversed)
                {
                    signals.Start[coil] = level;
                }
                else
                {
                    signals.End[coil] = level;
                }
            }
            return;
        }
        signals.Start[coil] = start;
        signals.End[coil] = end;
    }

    private static SignalSpectrum Combine(IEnumerable<SignalSpectrum> signals) =>
        signals.Aggregate(default(SignalSpectrum), (total, signal) => total.Combine(signal));

    private static bool IsVisible(SignalSpectrum signal) =>
        Math.Max(signal.Bass, Math.Max(signal.Mids, signal.Treble)) >= MinimumVisibleLevel;
}
