using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.Displayers;

public partial class PointSignalModal
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter, EditorRequired]
    public ConnectionPoint Point { get; set; } = default!;

    [Parameter, EditorRequired]
    public IReadOnlyDictionary<ConnectionPoint, IReadOnlyDictionary<CoilPair, PointSignal>> PointSignals { get; set; } = default!;

    [Parameter]
    public EventCallback OnClose { get; set; }

    #endregion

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
