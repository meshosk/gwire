using Gwire.Models;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;
using System.Globalization;

namespace Gwire.Components.Renderers;

/// <summary>
/// Draws a ribbon in the coil color for each reachable coil contribution and a ring around the pins of every coil
/// whose signal goes through an output, also when its signal is hidden.
/// Renders only when it gets a new <see cref="Trace"/> or the history freezes or unfreezes (hidden while frozen): the parent
/// re-renders on every selection or view change, and Blazor re-renders a child with an object parameter each time,
/// although the ribbons are the same.
/// </summary>
public partial class SignalRibbons : IDisposable
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// The traced signal to draw. It is never changed in place, so a new trace is a new reference.
    /// </summary>
    [Parameter, EditorRequired]
    public SignalTraceResult Trace { get; set; } = default!;

    #endregion

    /// <summary>
    /// The spectrum is sampled at this many frequencies; the ribbon width is their average.
    /// </summary>
    private const int SpectrumSamples = 32;

    /// <summary>
    /// Width of a ribbon at 0 dB.
    /// </summary>
    private const float SignalWidth = 10;

    /// <summary>
    /// Distance between the center lines of the ribbons of several coils on one connection.
    /// </summary>
    private const float SignalSpacing = 16;

    /// <summary>
    /// White outline on each side of a ribbon where it crosses over a ribbon drawn earlier.
    /// </summary>
    private const float OutlineWidth = 5;

    /// <summary>
    /// The thinnest ribbon, at <see cref="SignalSpectrum.SilentDecibels"/> (-40 dB) and below.
    /// </summary>
    private const float MinimumWidth = 1;

    /// <summary>
    /// A ribbon silent at both ends (every band at <see cref="SignalSpectrum.SilentDecibels"/> or below) is drawn this wide, with moving dark dots.
    /// </summary>
    private const float SilentWidth = 5;

    /// <summary>
    /// Ribbon widths follow decibels: <see cref="SignalWidth"/> at 0 dB, <see cref="MinimumWidth"/> at -40 dB and below, wider above 0 dB.
    /// </summary>
    private const double DecibelRange = -SignalSpectrum.SilentDecibels;

    /// <summary>
    /// Elements whose two ends carry different levels are drawn narrowing in this many pieces.
    /// </summary>
    private const int TaperPieces = 8;

    /// <summary>
    /// The trace of the last render, see <see cref="ShouldRender"/>.
    /// </summary>
    private SignalTraceResult? renderedTrace;

    /// <summary>
    /// Whether the history was frozen in the last render, see <see cref="ShouldRender"/>.
    /// </summary>
    private bool renderedFrozen;

    protected override void OnInitialized() => Context.History.FrozenChanged += StateHasChanged;

    /// <summary>
    /// Renders only a new trace or a change of the frozen state. Blazor calls this already in <c>StateHasChanged</c>, before a new
    /// <see cref="Trace"/> may arrive, so the drawn state is remembered by the render itself (<see cref="RememberRenderedState"/>).
    /// </summary>
    protected override bool ShouldRender() =>
        !ReferenceEquals(Trace, renderedTrace) || renderedFrozen != Context.History.IsFrozen;

    /// <summary>
    /// Stores what is being drawn; called at the start of the markup.
    /// </summary>
    private void RememberRenderedState()
    {
        renderedTrace = Trace;
        renderedFrozen = Context.History.IsFrozen;
    }

    /// <summary>
    /// Ribbon width for the spectrum: its level in decibels averaged over the frequencies.
    /// </summary>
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

    /// <summary>
    /// Whether every band is at <see cref="SignalSpectrum.SilentDecibels"/> or below.
    /// </summary>
    private static bool IsSilent(SignalSpectrum spectrum) =>
        SignalSpectrum.ToDecibels(Math.Max(spectrum.Bass, Math.Max(spectrum.Mids, spectrum.Treble))) <= SignalSpectrum.SilentDecibels;

    /// <summary>
    /// Whether the coil's signal is silent at both ends of the connection.
    /// </summary>
    private static bool IsSilent(SignalConnection connection, CoilPair coil) =>
        IsSilent(connection.Signals[coil]) && IsSilent(connection.EndSignals[coil]);

    /// <summary>
    /// SVG paths and widths of the coil's ribbon: one piece when the level stays the same, otherwise pieces that change width from
    /// one end to the other. A silent ribbon has one width.
    /// </summary>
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

    /// <summary>
    /// Width of the coil's whole ribbon (the average of its two ends), used for the flow animation and the crossing outlines.
    /// </summary>
    private static float GetFlowWidth(SignalConnection connection, CoilPair coil) => IsSilent(connection, coil)
        ? SilentWidth
        : (GetWidth(connection.Signals[coil]) + GetWidth(connection.EndSignals[coil])) / 2;

    /// <summary>
    /// The center line, its bounding box and the width of every coil's ribbon, in drawing order.
    /// </summary>
    private List<(SignalConnection Connection, Point[] Line, (Point Min, Point Max) Bounds, float Width)> GetLanes() =>
        Trace.Connections.SelectMany(connection => connection.Coils.Select((coil, coilIndex) =>
        {
            var line = SignalPathGeometry.GetPolyline(connection.From, connection.To, (coilIndex - (connection.Coils.Count - 1) / 2f) * SignalSpacing);
            return (connection, line, SignalPathGeometry.GetBounds(line), GetFlowWidth(connection, coil));
        })).ToList();

    /// <summary>
    /// Outline pieces where the connection's ribbons cross over ribbons drawn before them.
    /// </summary>
    private static IEnumerable<(string Path, float Width)> GetCrossingOutlines(
        List<(SignalConnection Connection, Point[] Line, (Point Min, Point Max) Bounds, float Width)> lanes, SignalConnection connection)
    {
        var first = lanes.FindIndex(lane => ReferenceEquals(lane.Connection, connection));
        foreach (var top in lanes.Where(lane => ReferenceEquals(lane.Connection, connection)))
        {
            foreach (var under in lanes.Take(first).Where(under => SignalPathGeometry.Overlap(top.Bounds, under.Bounds)))
            {
                foreach (var path in SignalPathGeometry.GetCrossings(top.Line, top.Width, under.Line, under.Width, OutlineWidth))
                {
                    yield return (path, top.Width + 2 * OutlineWidth);
                }
            }
        }
    }

    /// <summary>
    /// Formats a width for SVG, with a decimal point in every culture.
    /// </summary>
    private static string FormatWidth(float width) => width.ToString(CultureInfo.InvariantCulture);

    public void Dispose() => Context.History.FrozenChanged -= StateHasChanged;
}
