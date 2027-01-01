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
/// a bend point there, or takes the one already there, and drags it until the release, as one undoable action. A circle in
/// the cable color shows where the press would add a bend point; outside cable mode, where the context menu of the cable
/// would add it.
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
    /// The cable under the pointer and the position on it where a bend point would be added; null when it would not.
    /// </summary>
    private (CablePart Cable, Point Position)? bendPreview;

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
    /// Cancels the unfinished cable or drag when cable mode is turned off. Hides the bend point preview until the pointer
    /// moves, because the scheme may have changed under it.
    /// </summary>
    protected override void OnParametersSet()
    {
        bendPreview = null;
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
    /// Without either, shows where a bend point would be added on the cable under the pointer. While a bend point is
    /// dragged, only moves the bend point.
    /// </summary>
    [JSInvokable]
    public void MovePointer(float x, float y)
    {
        if (draggedCable is not null)
        {
            draggedCable.BendPoints[draggedBendIndex] = new CableBendPoint(dragStartBend.X + (x - dragStartPointer.X),
                dragStartBend.Y + (y - dragStartPointer.Y), dragStartBend.IsRounded);
            draggedCable.NotifyChanged();
            StateHasChanged();
            return;
        }

        var cable = Context.DrawnCable;
        if (cable is null && Context.History.IsFrozen)
        {
            return;
        }

        var previousTarget = target;
        var hadBendPreview = bendPreview is not null;
        var position = new Point(x, y);
        target = Context.FindNearestPartPoint(position);
        if (cable is not null)
        {
            cable.Points[1].LocalPosition = target?.GetSchemePosition() ?? position;
        }
        bendPreview = cable is null && target is null && FindBend(position) is (var bendCable, _, { } newPosition)
            ? (bendCable, newPosition)
            : null;
        if (cable is not null || hadBendPreview || bendPreview is not null || !ReferenceEquals(previousTarget, target))
        {
            StateHasChanged();
        }
    }

    /// <summary>
    /// Outside cable mode, shows where "Add bend point" in the context menu of the cable under the pointer would add it.
    /// </summary>
    [JSInvokable]
    public void HoverCable(float x, float y)
    {
        var position = new Point(x, y);
        // The context menu belongs to the top cable whose line, 4 wide, is under the pointer. The selected one is drawn last.
        var cable = Context.History.IsFrozen
            ? null
            : Context.State.Circuit.Parts.OfType<CablePart>()
                .OrderBy(candidate => ReferenceEquals(candidate, Context.State.SelectedPart))
                .LastOrDefault(candidate => candidate.GetDistance(position) <= 2f);
        bendPreview = cable?.FindBendPointInsertion(position) is { } bend ? (cable, bend.Position) : null;
        StateHasChanged();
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
    /// Finishes the drag of a bend point and records it, including an added bend point, as one undoable action. Selects the
    /// cable, so its bend points are visible.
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
            // Recording the action re-renders the page, also with the new selection.
            Context.State.SelectedPart = cable;
            Context.History.addRedoAction(action);
        }
        else if (!ReferenceEquals(Context.State.SelectedPart, cable))
        {
            // Completes synchronously: it only re-renders the page.
            _ = Context.ChangeState(state => state.SelectedPart = cable);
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
        bendPreview = null;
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
    /// Finds the cable at the position and its bend point there. Without one, <c>NewPosition</c> is where to add it on the
    /// cable and <c>Index</c> is the index to insert it at.
    /// </summary>
    /// <returns>Null when there is no cable at the position or a bend point cannot be added there.</returns>
    private (CablePart Cable, int Index, Point? NewPosition)? FindBend(Point position)
    {
        // 9 screen pixels at any zoom; a bend point is at least as easy to hit as its handle.
        var tolerance = 9f / Context.State.Zoom;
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
                return null;
            }
            bendIndex = cable.FindBendPoint(position, bendRadius);
        }

        if (bendIndex is { } existingIndex)
        {
            return (cable!, existingIndex, null);
        }
        return cable!.FindBendPointInsertion(position, tolerance) is { } bend
            ? (cable, bend.Index, bend.Position)
            : null;
    }

    /// <summary>
    /// Starts dragging the bend point at the position. When the position is on a cable without a bend point there, adds one.
    /// The cable is selected only at the end of the drag, because that re-renders the page and would delay its start.
    /// </summary>
    /// <returns>False when <see cref="FindBend"/> finds nothing at the position.</returns>
    private bool StartBendDrag(Point position)
    {
        if (FindBend(position) is not var (cable, index, newPosition))
        {
            return false;
        }

        var bends = cable.BendPoints.ToArray();
        if (newPosition is { } added)
        {
            cable.BendPoints.Insert(index, new CableBendPoint(added.X, added.Y, Context.State.RoundedBendsEnabled));
        }

        bendPreview = null;
        draggedCable = cable;
        draggedBendIndex = index;
        dragStartPointer = position;
        dragStartBend = cable.BendPoints[draggedBendIndex];
        dragStartBends = bends;
        Context.History.Freeze();
        cable.NotifyChanged();
        StateHasChanged();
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
