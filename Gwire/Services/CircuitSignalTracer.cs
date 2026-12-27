using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;

namespace Gwire.Services;

/// <summary>
/// Shows how each coil's signal flows from its start pin (where it leaves the coil toward an output) to its other
/// pin and how the parts on the way shape it. See <see cref="SignalPropagation"/> for the rules.
/// </summary>
public static class CircuitSignalTracer
{
    public static IReadOnlyList<SignalConnection> Trace(Circuit circuit) => TraceWithPoints(circuit).Connections;

    /// <param name="hiddenParts">Parts whose coils are only listed in <see cref="SignalTraceResult.Coils"/>.</param>
    public static SignalTraceResult TraceWithPoints(Circuit circuit, IReadOnlySet<CircuitPart>? hiddenParts = null)
    {
        var connections = new Dictionary<(ConnectionPoint From, ConnectionPoint To),
            (Dictionary<CoilPair, SignalSpectrum> Start, Dictionary<CoilPair, SignalSpectrum> End)>();
        var reverseFlow = new Dictionary<(ConnectionPoint From, ConnectionPoint To), HashSet<CoilPair>>();
        var pointSignals = new Dictionary<ConnectionPoint, Dictionary<CoilPair, PointSignal>>();
        var outputs = circuit.Parts.OfType<CircuitPart>().SelectMany(part => part.ConnectionPairs).OfType<OutputPair>().ToList();
        var coils = new List<CoilPair>();
        foreach (var (part, coil) in circuit.Parts.OfType<CircuitPart>()
                     .SelectMany(part => part.ConnectionPairs.OfType<CoilPair>().Select(coil => (part, coil))))
        {
            var network = new SignalNetwork(circuit, coil);
            // A coil whose signal does not go through an output is not shown.
            if (SignalPathFinder.FindStartPin(coil, network, outputs) is not { } start)
            {
                continue;
            }
            coils.Add(coil);
            if (hiddenParts?.Contains(part) == true)
            {
                continue;
            }
            var paths = SignalPathFinder.FindConnections(coil, network);
            var (points, flows) = SignalPropagation.Calculate(coil, start.Pin, start.Output, network, paths);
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
                AddConnection(connections, reverseFlow, flow, coil);
            }
        }

        return new SignalTraceResult(
            coils,
            connections.Select(connection => new SignalConnection(
                    connection.Key.From, connection.Key.To, connection.Value.Start, connection.Value.End)
                {
                    ReverseFlow = reverseFlow[connection.Key]
                }).ToList(),
            pointSignals.ToDictionary(entry => entry.Key,
                entry => (IReadOnlyDictionary<CoilPair, PointSignal>)entry.Value));
    }

    private static void AddConnection(
        Dictionary<(ConnectionPoint From, ConnectionPoint To),
            (Dictionary<CoilPair, SignalSpectrum> Start, Dictionary<CoilPair, SignalSpectrum> End)> connections,
        Dictionary<(ConnectionPoint From, ConnectionPoint To), HashSet<CoilPair>> reverseFlow,
        SignalFlow flow, CoilPair coil)
    {
        var (from, to, start, end) = (flow.From, flow.To, flow.Start, flow.End);
        var reversed = connections.ContainsKey((to, from));
        var key = reversed ? (to, from) : (from, to);
        if (!connections.TryGetValue(key, out var signals))
        {
            signals = (new Dictionary<CoilPair, SignalSpectrum>(), new Dictionary<CoilPair, SignalSpectrum>());
            connections.Add(key, signals);
            reverseFlow.Add(key, []);
        }
        if (reversed)
        {
            reverseFlow[key].Add(coil);
            (start, end) = (end, start);
        }
        // Parallel parts between the same two points share one ribbon. Each of them starts at the level of the point
        // they leave and ends at the level of the point they join, so the first one already shows it.
        if (signals.Start.ContainsKey(coil))
        {
            return;
        }
        signals.Start[coil] = start;
        signals.End[coil] = end;
    }
}
