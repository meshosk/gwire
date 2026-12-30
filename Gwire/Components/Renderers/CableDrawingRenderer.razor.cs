using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

/// <summary>
/// Cable mode: the first click starts a cable, the second one finishes it and adds it to the scheme as one undoable action.
/// Each end connects to the nearest part point, or stays free when none is close. Draws the unfinished cable and highlights
/// the point the next click connects to. Pressing on a cable, away from part points and while no cable is being drawn, adds
/// a bend point there, or takes the one already there, and drags it until the release, as one undoable action.
/// The pointer and the keys come from <c>cable-drawing.js</c>.
/// </summary>
public partial class CableDrawingRenderer : IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    #endregion

    /// <summary>
    /// The highlighted part point the next click connects to.
    /// </summary>
    private ConnectionPoint? target;

    /// <summary>
    /// The part point the start of the drawn cable connects to; null when it is free.
    /// </summary>
    private ConnectionPoint? startTarget;

    /// <summary>
    /// The cable whose bend point is being dragged, or null.
    /// </summary>
    private CablePart? draggedCable;

    private int draggedBendIndex;

    /// <summary>
    /// Pointer position in scheme coordinates when the drag of the bend point started.
    /// </summary>
    private Point dragStartPointer;

    private CableBendPoint dragStartBend;

    /// <summary>
    /// All bend points before the drag, without the added one; used for the undo action and to roll back a canceled drag.
    /// </summary>
    private CableBendPoint[] dragStartBends = [];

    private DotNetObjectReference<CableDrawingRenderer>? receiver;
    private IJSObjectReference? subscription;

    /// <summary>
    /// Cancels the unfinished cable or drag when cable mode is turned off.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (!Context.State.CableModeEnabled)
        {
            CancelDrawing();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            receiver = DotNetObjectReference.Create(this);
            subscription = await JS.InvokeAsync<IJSObjectReference>("gwire.attachCableDrawing", Context.EditorElement, receiver);
        }
    }

    /// <summary>
    /// Highlights the part point nearest to the pointer and moves the loose end of the drawn cable to it, or to the pointer.
    /// While a bend point is dragged, only moves the bend point.
    /// </summary>
    [JSInvokable]
    public void MovePointer(float x, float y)
    {
        if (draggedCable is not null)
        {
            draggedCable.BendPoints[draggedBendIndex] = new CableBendPoint(dragStartBend.X + (x - dragStartPointer.X),
                dragStartBend.Y + (y - dragStartPointer.Y), dragStartBend.IsRounded);
            draggedCable.NotifyChanged();
            return;
        }

        var cable = Context.DrawnCable;
        if (cable is null && Context.History.IsFrozen)
        {
            return;
        }

        var previousTarget = target;
        var position = new Point(x, y);
        target = Context.FindNearestPartPoint(position);
        if (cable is not null)
        {
            cable.Points[1].LocalPosition = target?.GetSchemePosition() ?? position;
        }
        if (cable is not null || !ReferenceEquals(previousTarget, target))
        {
            StateHasChanged();
        }
    }

    /// <summary>
    /// Finishes the drawn cable at the pointer. Without one, starts dragging a bend point of the cable under the pointer,
    /// or starts a new cable; a part point near the pointer has priority over the cable.
    /// </summary>
    /// <returns>True when a drag of a bend point started; it lasts until <see cref="EndBendDrag"/>.</returns>
    [JSInvokable]
    public bool Click(float x, float y)
    {
        if (Context.DrawnCable is null && Context.History.IsFrozen)
        {
            return false;
        }

        MovePointer(x, y);
        if (Context.DrawnCable is { } cable)
        {
            FinishCable(cable);
        }
        else if (target is null && StartBendDrag(new Point(x, y)))
        {
            return true;
        }
        else
        {
            StartCable(target?.GetSchemePosition() ?? new Point(x, y));
        }
        StateHasChanged();
        return false;
    }

    /// <summary>
    /// Finishes the drag of a bend point and records it, including an added bend point, as one undoable action.
    /// </summary>
    [JSInvokable]
    public void EndBendDrag(float x, float y)
    {
        if (draggedCable is not { } cable)
        {
            return;
        }

        MovePointer(x, y);
        draggedCable = null;
        var action = new ChangeCableRouteAction(cable, dragStartBends, cable.BendPoints);
        if (action.HasChanges)
        {
            Context.History.addRedoAction(action);
        }
        Context.History.Unfreeze();
    }

    /// <summary>
    /// Drops the drawn cable and the highlight, or takes back the drag of a bend point, including an added bend point.
    /// </summary>
    /// <returns>True when a cable was being drawn or a bend point dragged.</returns>
    [JSInvokable]
    public bool CancelDrawing()
    {
        target = null;
        startTarget = null;
        var wasDrawing = Context.DrawnCable is not null || draggedCable is not null;
        if (wasDrawing)
        {
            if (draggedCable is { } cable)
            {
                draggedCable = null;
                new ChangeCableRouteAction(cable, dragStartBends, cable.BendPoints).Undo();
            }
            Context.DrawnCable = null;
            Context.History.Unfreeze();
        }
        StateHasChanged();
        return wasDrawing;
    }

    /// <summary>
    /// Turns cable mode on or off with the C key; not during another edit, such as dragging a part.
    /// </summary>
    [JSInvokable]
    public Task ToggleCableMode() => Context.DrawnCable is null && Context.History.IsFrozen
        ? Task.CompletedTask
        : Context.ToggleCableMode();

    /// <summary>
    /// Switches new bend points between sharp and rounded with the B key, also outside cable mode.
    /// </summary>
    [JSInvokable]
    public Task ToggleRoundedBends() => Context.ToggleRoundedBends();

    /// <summary>
    /// Starts dragging the bend point at the position. When the position is on a cable without a bend point there, adds one.
    /// The cable is selected, so its bend points are visible.
    /// </summary>
    /// <returns>False when there is no cable at the position.</returns>
    private bool StartBendDrag(Point position)
    {
        // 6 screen pixels at any zoom; a bend point is at least as easy to hit as its handle.
        var tolerance = 6f / Context.State.Zoom;
        var bendRadius = MathF.Max(7f, tolerance);

        // The handle of a rounded bend point lies off the line, so the visible handles of the selected cable go first.
        var cable = Context.State.SelectedPart as CablePart;
        var bendIndex = cable?.FindBendPoint(position, bendRadius);
        if (bendIndex is null)
        {
            // The nearest cable; of equally near ones the top one, which is drawn last.
            cable = Context.State.Circuit.Parts.OfType<CablePart>()
                .OrderBy(candidate => ReferenceEquals(candidate, Context.State.SelectedPart))
                .Reverse()
                .MinBy(candidate => candidate.GetDistance(position));
            if (cable is null || cable.GetDistance(position) > tolerance)
            {
                return false;
            }
            bendIndex = cable.FindBendPoint(position, bendRadius);
        }

        var bends = cable!.BendPoints.ToArray();
        if (bendIndex is null)
        {
            if (cable.FindBendPointInsertion(position, tolerance) is not { } bend)
            {
                return false;
            }
            bendIndex = bend.Index;
            cable.BendPoints.Insert(bend.Index, new CableBendPoint(bend.Position.X, bend.Position.Y, Context.State.RoundedBendsEnabled));
        }

        draggedCable = cable;
        draggedBendIndex = bendIndex.Value;
        dragStartPointer = position;
        dragStartBend = cable.BendPoints[draggedBendIndex];
        dragStartBends = bends;
        Context.History.Freeze();
        if (!ReferenceEquals(Context.State.SelectedPart, cable))
        {
            // Completes synchronously: it only re-renders the page.
            _ = Context.ChangeState(state => state.SelectedPart = cable);
        }
        cable.NotifyChanged();
        return true;
    }

    private void StartCable(Point position)
    {
        var cable = new CablePart { Name = $"Cable {Context.State.Circuit.Parts.OfType<CablePart>().Count() + 1}" };
        cable.Points[0].LocalPosition = position;
        cable.Points[1].LocalPosition = position;
        startTarget = target;
        Context.DrawnCable = cable;
        Context.History.Freeze();
    }

    /// <summary>
    /// Connects the ends and adds the cable to the scheme. A click where the cable starts is ignored, because the cable would
    /// have no length.
    /// </summary>
    private void FinishCable(CablePart cable)
    {
        var start = cable.Points[0].LocalPosition;
        var end = cable.Points[1].LocalPosition;
        if (MathF.Abs(end.X - start.X) < 5 && MathF.Abs(end.Y - start.Y) < 5)
        {
            return;
        }

        try
        {
            if (startTarget is not null)
            {
                cable.Points[0].Connect(startTarget);
            }
            if (target is not null)
            {
                cable.Points[1].Connect(target);
            }
            var action = new AddPartAction(Context.State.Circuit, Context.State, cable);
            action.Redo();
            Context.History.addRedoAction(action);
        }
        finally
        {
            CancelDrawing();
        }
    }

    /// <summary>
    /// Cancels an unfinished cable or drag, so the history does not stay frozen, and detaches the pointer and key handlers.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        CancelDrawing();
        if (subscription is not null)
        {
            await subscription.InvokeVoidAsync("detach");
            await subscription.DisposeAsync();
        }
        receiver?.Dispose();
    }
}
