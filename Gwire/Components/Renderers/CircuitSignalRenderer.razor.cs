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
/// Draws a continuous bass-to-treble color ribbon for each reachable coil contribution.
/// </summary>
public partial class CircuitSignalRenderer : IDisposable
{
    private const int GradientSteps = 32;
    private const float SignalWidth = 14;
    private const float SignalSpacing = 16;
    // The way back to a coil's Ground carries no level and is drawn at this fixed width.
    private const float ReturnWidth = 4;
    // Ribbon widths follow decibels: a level is full at 0 dB and empty when silent; a side branch
    // is wider the more it lowers the output, on the same scale.
    private const double DecibelRange = -SignalSpectrum.SilentDecibels;
    // Elements whose two ends carry different levels are drawn narrowing in this many pieces.
    private const int TaperPieces = 8;
    private readonly HashSet<BaseCircuitPart> observedParts = [];
    private SignalTraceResult? trace;

    private IReadOnlyList<SignalConnection> connections => trace?.Connections ?? [];

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter]
    public bool Enabled { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    protected override void OnParametersSet()
    {
        var parts = Enabled ? Context.State.Circuit.Parts.ToHashSet() : new HashSet<BaseCircuitPart>();
        foreach (var part in observedParts.Except(parts).ToArray())
        {
            part.Changed -= HandleChanged;
            observedParts.Remove(part);
        }
        foreach (var part in parts.Except(observedParts))
        {
            part.Changed += HandleChanged;
            observedParts.Add(part);
        }
        trace = Enabled ? CircuitSignalTracer.TraceWithPoints(Context.State.Circuit) : null;
    }

    private void HandleChanged()
    {
        trace = Enabled ? CircuitSignalTracer.TraceWithPoints(Context.State.Circuit) : null;
        StateHasChanged();
    }

    private static float[] GetGradientWidths(SignalSpectrum spectrum, SignalRole role)
    {
        var widths = new float[GradientSteps];
        for (var step = 0; step < GradientSteps; step++)
        {
            var decibels = SignalSpectrum.ToDecibels(spectrum.GetLevel((step + 0.5) / GradientSteps));
            var share = role == SignalRole.Taken ? -decibels / DecibelRange : 1 + decibels / DecibelRange;
            widths[step] = (float)(SignalWidth / GradientSteps * Math.Clamp(share, 0, 1));
        }
        return widths;
    }

    private static IEnumerable<(string Path, float Width, int Step)> GetBands(
        SignalConnection connection, CoilPair coil, float coilOffset)
    {
        var start = GetGradientWidths(connection.Signals[coil], connection.Roles[coil]);
        var end = GetGradientWidths(connection.EndSignals[coil], connection.Roles[coil]);
        var pieces = start.Zip(end).Any(widths => MathF.Abs(widths.First - widths.Second) > 0.01f) ? TaperPieces : 1;
        for (var piece = 0; piece < pieces; piece++)
        {
            var position = (piece + 0.5f) / pieces;
            var widths = start.Zip(end, (first, second) => first + (second - first) * position).ToArray();
            var nextOffset = coilOffset - widths.Sum() / 2;
            for (var step = 0; step < GradientSteps; step++)
            {
                var offset = nextOffset + widths[step] / 2;
                nextOffset += widths[step];
                if (widths[step] <= 0)
                {
                    continue;
                }
                var path = SignalPathGeometry.GetPath(connection.From, connection.To, offset,
                    (float)piece / pieces, (piece + 1f) / pieces);
                if (path.Length > 0)
                {
                    yield return (path, widths[step], step);
                }
            }
        }
    }

    private static float GetFlowWidth(SignalConnection connection, CoilPair coil) =>
        (GetGradientWidths(connection.Signals[coil], connection.Roles[coil]).Sum()
            + GetGradientWidths(connection.EndSignals[coil], connection.Roles[coil]).Sum()) / 2;

    // Keep adjacent gradient strokes joined as their widths change.
    private static string GradientStrokeWidth(float width) =>
        (width + Math.Min(0.2f, width / 2)).ToString(CultureInfo.InvariantCulture);

    private static string GetGradientColor(string color, int step)
    {
        var position = step / (GradientSteps - 1f);
        var darkSide = position <= 0.5f;
        var percentage = darkSide ? 55 + position * 90 : 100 - (position - 0.5f) * 110;
        var shade = darkSide ? "black" : "white";
        return FormattableString.Invariant($"color-mix(in srgb, {color} {percentage}%, {shade})");
    }

    public void Dispose()
    {
        foreach (var part in observedParts)
        {
            part.Changed -= HandleChanged;
        }
    }
}
