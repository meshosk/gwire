using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.Displayers;

public partial class PointSignalModal
{
    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter, EditorRequired]
    public ConnectionPoint Point { get; set; } = default!;

    [Parameter, EditorRequired]
    public IReadOnlyDictionary<ConnectionPoint, IReadOnlyDictionary<CoilPair, PointSignal>> PointSignals { get; set; } = default!;

    [Parameter]
    public EventCallback OnClose { get; set; }

    /// <summary>
    /// The signals at this spot: this point's own, except that a coil which only returns to Ground here shows what a
    /// point connected to it carries (a cable end on a capacitor pin shows what the capacitor takes).
    /// </summary>
    private IReadOnlyDictionary<CoilPair, PointSignal> Signals
    {
        get
        {
            var signals = PointSignals.TryGetValue(Point, out var own) ? own.ToDictionary() : new Dictionary<CoilPair, PointSignal>();
            foreach (var connected in Point.ConnectionPoints)
            {
                if (!PointSignals.TryGetValue(connected, out var others))
                {
                    continue;
                }
                foreach (var (coil, signal) in others)
                {
                    if (signal.Role != SignalRole.Return
                        && (!signals.TryGetValue(coil, out var current) || current.Role == SignalRole.Return))
                    {
                        signals[coil] = signal;
                    }
                }
            }
            return signals;
        }
    }

    /// <summary>
    /// Places the popup above its point in scheme coordinates and keeps its size independent of the zoom.
    /// </summary>
    private string Transform
    {
        get
        {
            var position = Point.LocalPosition;
            if (Point.Owner is CircuitPart part)
            {
                position = new Point(position.X + part.SchemePosition.X, position.Y + part.SchemePosition.Y);
            }

            return FormattableString.Invariant($"translate({position.X} {position.Y - 10}) scale({1 / Context.State.Zoom})");
        }
    }

    /// <summary>
    /// Turns the value red from <see cref="SignalSpectrum.FaintDecibels"/> to fully red at <see cref="SignalSpectrum.SilentDecibels"/>.
    /// </summary>
    private static string? GetDecibelStyle(double level)
    {
        var decibels = SignalSpectrum.ToDecibels(level);
        if (decibels >= SignalSpectrum.FaintDecibels)
        {
            return null;
        }
        var red = Math.Clamp((SignalSpectrum.FaintDecibels - decibels) / (SignalSpectrum.FaintDecibels - SignalSpectrum.SilentDecibels), 0, 1);
        return FormattableString.Invariant($"color: color-mix(in srgb, var(--bs-danger) {red * 100:0}%, var(--bs-body-color))");
    }

    private static string FormatDecibels(double level)
    {
        var decibels = SignalSpectrum.ToDecibels(level);
        return decibels < -60 ? "< -60 dB" : FormattableString.Invariant($"{decibels:+0.0;-0.0;0.0} dB");
    }
}
