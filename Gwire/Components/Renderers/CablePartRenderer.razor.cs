using Gwire.Models;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

public partial class CablePartRenderer : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter]
    public EventCallback OnDelete { get; set; }

    [Parameter]
    public bool IsSelected { get; set; }

    [Parameter]
    public EventCallback<bool> IsSelectedChanged { get; set; }

    [Parameter, EditorRequired]
    public CablePart CablePart { get; set; } = default!;

    #endregion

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

    private const float CableWidth = 4;
    private const float OutlineWidth = 5;
    private ElementReference elementReference;
    private readonly string elementReferenceId = $"cable-{Guid.NewGuid():N}";

    private Task SelectContextTarget() => Context.History.IsFrozen || IsSelected
        ? Task.CompletedTask
        : IsSelectedChanged.InvokeAsync(true);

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

    private bool CanAddBendPoint(Point position) =>
        !Context.History.IsFrozen && CablePart.FindBendPointInsertion(position) is not null;

    private void AddBendPoint(Point position)
    {
        if (CablePart.FindBendPointInsertion(position) is not { } bend)
        {
            return;
        }

        var bends = CablePart.BendPoints.ToList();
        bends.Insert(bend.Index, new CableBendPoint(bend.Position.X, bend.Position.Y));
        Context.ExecuteAction(new ChangeCableRouteAction(CablePart, CablePart.BendPoints, bends));
    }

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
