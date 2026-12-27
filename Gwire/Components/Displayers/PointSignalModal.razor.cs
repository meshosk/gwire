using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.Displayers;

/// <summary>
/// Signal mode popup of one connection point: the level of each coil's signal at the point and their combined signal,
/// in decibels per band (bass, mids, treble). It is drawn inside the scheme SVG and follows its point.
/// </summary>
public partial class PointSignalModal
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// The inspected point; the popup is placed above it.
    /// </summary>
    [Parameter, EditorRequired]
    public ConnectionPoint Point { get; set; } = default!;

    /// <summary>
    /// The traced signals of all points by coil (<see cref="SignalTraceResult.PointSignals"/>). A point that is missing here
    /// has no active signal.
    /// </summary>
    [Parameter, EditorRequired]
    public IReadOnlyDictionary<ConnectionPoint, IReadOnlyDictionary<CoilPair, PointSignal>> PointSignals { get; set; } = default!;

    /// <summary>
    /// Raised by the close button; the parent removes the popup.
    /// </summary>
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

    /// <summary>
    /// Formats a level relative to the coil's own signal as signed decibels; anything below -60 dB is shown as "&lt; -60 dB".
    /// </summary>
    private static string FormatDecibels(double level)
    {
        var decibels = SignalSpectrum.ToDecibels(level);
        return decibels < -60 ? "< -60 dB" : FormattableString.Invariant($"{decibels:+0.0;-0.0;0.0} dB");
    }
}
