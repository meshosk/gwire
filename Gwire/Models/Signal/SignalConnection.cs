using Gwire.Models.Base;
using Gwire.Models.Pairs;

namespace Gwire.Models.Signal;

/// <summary>
/// A connection reached by coil signals and its illustrative levels: Signals at From, EndSignals at To.
/// </summary>
public sealed record SignalConnection(
    ConnectionPoint From, ConnectionPoint To, IReadOnlyDictionary<CoilPair, SignalSpectrum> Signals,
    IReadOnlyDictionary<CoilPair, SignalSpectrum> EndSignals)
{
    public IReadOnlySet<CoilPair> ReverseFlow { get; init; } = new HashSet<CoilPair>();

    /// <summary>
    /// What each coil's signal means on this connection: a level, what a side branch takes from the output, or the way
    /// back to Ground (no level).
    /// </summary>
    public IReadOnlyDictionary<CoilPair, SignalRole> Roles { get; init; } = new Dictionary<CoilPair, SignalRole>();

    public IReadOnlyList<CoilPair> Coils => Signals.Keys.ToArray();
}
