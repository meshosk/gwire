using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Services;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;
using System.Globalization;

namespace Gwire.Components.Renderers;

/// <summary>
/// Draws a ribbon in the coil color for each reachable coil contribution.
/// </summary>
public partial class CircuitSignalRenderer : IDisposable
{
    // The spectrum is sampled at this many frequencies; the ribbon width is their average.
    private const int SpectrumSamples = 32;
    private const float SignalWidth = 10;
    private const float SignalSpacing = 16;
    // White outline on each side of a ribbon where it crosses over a ribbon drawn earlier.
    private const float OutlineWidth = 5;
    // The thinnest ribbon, at SilentDecibels (-40 dB) and below.
    private const float MinimumWidth = 1;
    // A ribbon silent at both ends (every band at SilentDecibels or below) is drawn this wide, with moving dark dots.
    private const float SilentWidth = 5;
    // Ribbon widths follow decibels: SignalWidth at 0 dB, MinimumWidth at -40 dB and below, wider above 0 dB.
    private const double DecibelRange = -SignalSpectrum.SilentDecibels;
    // Elements whose two ends carry different levels are drawn narrowing in this many pieces.
    private const int TaperPieces = 8;
    private readonly HashSet<BaseCircuitPart> observedParts = [];
    private SignalTraceResult? trace;
    // The hidden parts the current trace was computed with.
    private HashSet<CircuitPart> tracedHiddenParts = [];

    private IReadOnlyList<SignalConnection> connections => trace?.Connections ?? [];

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter]
    public bool Enabled { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Traces again only when signal mode turns on, parts are added or removed, or the hidden parts change;
    /// changes of the parts themselves (wiring, values, states, positions) come through <see cref="HandleChanged"/>.
    /// </summary>
    protected override void OnParametersSet()
    {
        var parts = Enabled ? Context.State.Circuit.Parts.ToHashSet() : new HashSet<BaseCircuitPart>();
        var partsChanged = false;
        foreach (var part in observedParts.Except(parts).ToArray())
        {
            part.Changed -= HandleChanged;
            observedParts.Remove(part);
            partsChanged = true;
        }
        foreach (var part in parts.Except(observedParts))
        {
            part.Changed += HandleChanged;
            observedParts.Add(part);
            partsChanged = true;
        }

        if (!Enabled)
        {
            trace = null;
        }
        else if (trace is null || partsChanged || !tracedHiddenParts.SetEquals(Context.State.HiddenSignalParts))
        {
            Retrace();
        }
    }

    private void HandleChanged()
    {
        Retrace();
        StateHasChanged();
    }

    private void Retrace()
    {
        tracedHiddenParts = Context.State.HiddenSignalParts.ToHashSet();
        trace = CircuitSignalTracer.TraceWithPoints(Context.State.Circuit, Context.State.HiddenSignalParts);
    }

    private static float GetWidth(SignalSpectrum spectrum)
    {
        var width = 0f;
        for (var sample = 0; sample < SpectrumSamples; sample++)
        {
            var decibels = SignalSpectrum.ToDecibels(spectrum.GetLevel((sample + 0.5) / SpectrumSamples));
            var position = (float)Math.Max(1 + decibels / DecibelRange, 0);
            width += (MinimumWidth + (SignalWidth - MinimumWidth) * position) / SpectrumSamples;
        }
        return width;
    }

    private static bool IsSilent(SignalSpectrum spectrum) =>
        SignalSpectrum.ToDecibels(Math.Max(spectrum.Bass, Math.Max(spectrum.Mids, spectrum.Treble))) <= SignalSpectrum.SilentDecibels;

    private static bool IsSilent(SignalConnection connection, CoilPair coil) =>
        IsSilent(connection.Signals[coil]) && IsSilent(connection.EndSignals[coil]);

    private static IEnumerable<(string Path, float Width)> GetPieces(SignalConnection connection, CoilPair coil, float coilOffset)
    {
        if (IsSilent(connection, coil))
        {
            var path = SignalPathGeometry.GetPath(connection.From, connection.To, coilOffset);
            if (path.Length > 0)
            {
                yield return (path, SilentWidth);
            }
            yield break;
        }
        var start = GetWidth(connection.Signals[coil]);
        var end = GetWidth(connection.EndSignals[coil]);
        var pieces = MathF.Abs(start - end) > 0.01f ? TaperPieces : 1;
        for (var piece = 0; piece < pieces; piece++)
        {
            var path = SignalPathGeometry.GetPath(connection.From, connection.To, coilOffset,
                (float)piece / pieces, (piece + 1f) / pieces);
            if (path.Length > 0)
            {
                yield return (path, start + (end - start) * (piece + 0.5f) / pieces);
            }
        }
    }

    private static float GetFlowWidth(SignalConnection connection, CoilPair coil) => IsSilent(connection, coil)
        ? SilentWidth
        : (GetWidth(connection.Signals[coil]) + GetWidth(connection.EndSignals[coil])) / 2;

    /// <summary>
    /// The center line and width of every coil's ribbon, in drawing order.
    /// </summary>
    private List<(SignalConnection Connection, Point[] Line, float Width)> GetLanes() =>
        connections.SelectMany(connection => connection.Coils.Select((coil, coilIndex) => (connection,
            SignalPathGeometry.GetPolyline(connection.From, connection.To, (coilIndex - (connection.Coils.Count - 1) / 2f) * SignalSpacing),
            GetFlowWidth(connection, coil)))).ToList();

    /// <summary>
    /// Outline pieces where the connection's ribbons cross over ribbons drawn before them.
    /// </summary>
    private static IEnumerable<(string Path, float Width)> GetCrossingOutlines(
        List<(SignalConnection Connection, Point[] Line, float Width)> lanes, SignalConnection connection)
    {
        var first = lanes.FindIndex(lane => ReferenceEquals(lane.Connection, connection));
        foreach (var top in lanes.Where(lane => ReferenceEquals(lane.Connection, connection)))
        {
            foreach (var under in lanes.Take(first))
            {
                foreach (var path in SignalPathGeometry.GetCrossings(top.Line, top.Width, under.Line, under.Width, OutlineWidth))
                {
                    yield return (path, top.Width + 2 * OutlineWidth);
                }
            }
        }
    }

    private static string FormatWidth(float width) => width.ToString(CultureInfo.InvariantCulture);

    public void Dispose()
    {
        foreach (var part in observedParts)
        {
            part.Changed -= HandleChanged;
        }
    }
}
