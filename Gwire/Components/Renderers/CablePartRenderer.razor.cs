using Gwire.Models;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

/// <summary>
/// Draws one cable of the scheme with its bend points (<see cref="CableBendPoints"/>) and end points, and offers its context
/// menu: color, add bend point, delete. Renders again when the cable reports a change.
/// </summary>
public partial class CablePartRenderer : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// Raised by Delete in the context menu; the parent deletes the cable.
    /// </summary>
    [Parameter]
    public EventCallback OnDelete { get; set; }

    /// <summary>
    /// Whether the cable is selected; a selected cable has an outline and shows its bend points.
    /// </summary>
    [Parameter]
    public bool IsSelected { get; set; }

    /// <summary>
    /// Raised with true when the user selects the cable by a click or by opening its context menu.
    /// </summary>
    [Parameter]
    public EventCallback<bool> IsSelectedChanged { get; set; }

    /// <summary>
    /// The drawn cable.
    /// </summary>
    [Parameter, EditorRequired]
    public CablePart CablePart { get; set; } = default!;

    #endregion

    /// <summary>
    /// SVG path data of the cable, including its bend points.
    /// </summary>
    private string CablePath => CablePart.GetPathData();

    /// <summary>
    /// Outline pieces where this cable crosses over cables drawn before it (the selected cable is drawn last).
    /// </summary>
    private IEnumerable<string> Crossings
    {
        get
        {
            var line = CablePart.GetPolyline();
            var bounds = SignalPathGeometry.GetBounds(line);
            return Context.State.Circuit.Parts.OfType<CablePart>()
                .OrderBy(cable => ReferenceEquals(cable, Context.State.SelectedPart))
                .TakeWhile(cable => !ReferenceEquals(cable, CablePart))
                .Select(cable => cable.GetPolyline())
                .Where(under => SignalPathGeometry.Overlap(bounds, SignalPathGeometry.GetBounds(under)))
                .SelectMany(under => SignalPathGeometry.GetCrossings(line, CableWidth, under, CableWidth, OutlineWidth));
        }
    }

    /// <summary>
    /// Width of the cable line, used to compute the crossings.
    /// </summary>
    private const float CableWidth = 4;

    /// <summary>
    /// Width of the white outline on each side of the cable where it crosses another one.
    /// </summary>
    private const float OutlineWidth = 5;

    private ElementReference elementReference;
    private readonly string elementReferenceId = $"cable-{Guid.NewGuid():N}";

    /// <summary>
    /// Selects the cable when its context menu opens, unless the history is frozen.
    /// </summary>
    private Task SelectContextTarget() => Context.History.IsFrozen || IsSelected
        ? Task.CompletedTask
        : IsSelectedChanged.InvokeAsync(true);

    /// <summary>
    /// Changes the cable color as one undoable action; an empty value means black.
    /// </summary>
    private void ChangeColor(string? color)
    {
        if (string.IsNullOrEmpty(color))
        {
            color = "#000000";
        }

        if (color == CablePart.Color)
        {
            return;
        }

        Context.ExecuteAction(new ChangeCableColorAction(CablePart, CablePart.Color, color));
    }

    /// <summary>
    /// Whether a bend point can be added: the position is on the cable, not on a point handle, and the history is not frozen.
    /// </summary>
    private bool CanAddBendPoint(Point position) =>
        !Context.History.IsFrozen && CablePart.FindBendPointInsertion(position) is not null;

    /// <summary>
    /// Adds a bend point, sharp or rounded as set in the toolbar, on the cable at the clicked position as one undoable action.
    /// </summary>
    private void AddBendPoint(Point position)
    {
        if (CablePart.FindBendPointInsertion(position) is not { } bend)
        {
            return;
        }

        var bends = CablePart.BendPoints.ToList();
        bends.Insert(bend.Index, new CableBendPoint(bend.Position.X, bend.Position.Y, Context.State.RoundedBendsEnabled));
        Context.ExecuteAction(new ChangeCableRouteAction(CablePart, CablePart.BendPoints, bends));
    }

    /// <summary>
    /// Moves the <c>Changed</c> subscription to the new cable when the parameter changes.
    /// </summary>
    public override async Task SetParametersAsync(ParameterView parameters)
    {
        var previousCablePart = CablePart;
        await base.SetParametersAsync(parameters);

        if (ReferenceEquals(previousCablePart, CablePart))
        {
            return;
        }

        if (previousCablePart is not null)
        {
            previousCablePart.Changed -= HandleChanged;
        }
        CablePart.Changed += HandleChanged;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("gwire.enablePointerCapture", elementReference);
        }
    }

    /// <summary>
    /// Selects the cable on a click.
    /// </summary>
    private Task Select() => IsSelected ? Task.CompletedTask : IsSelectedChanged.InvokeAsync(true);

    private void HandleChanged() => StateHasChanged();

    public void Dispose()
    {
        if (CablePart is not null)
        {
            CablePart.Changed -= HandleChanged;
        }
    }
}
