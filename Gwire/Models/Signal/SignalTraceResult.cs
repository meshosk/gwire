using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;

namespace Gwire.Models.Signal;

/// <summary>
/// A single calculation shared by signal ribbons and point inspection.
/// Point levels retain the identity of each contributing coil.
/// </summary>
/// <param name="Coils">Every coil whose signal goes through an output, also those left out of the other results as hidden.</param>
public sealed record SignalTraceResult(
    IReadOnlyList<CoilPair> Coils,
    IReadOnlyList<SignalConnection> Connections,
    IReadOnlyDictionary<ConnectionPoint, IReadOnlyDictionary<CoilPair, PointSignal>> PointSignals);
