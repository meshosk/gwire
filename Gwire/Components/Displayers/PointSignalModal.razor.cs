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
    public IReadOnlyDictionary<ConnectionPoint, IReadOnlyDictionary<CoilPair, SignalSpectrum>> PointSignals { get; set; } = default!;

    [Parameter]
    public EventCallback OnClose { get; set; }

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
}
