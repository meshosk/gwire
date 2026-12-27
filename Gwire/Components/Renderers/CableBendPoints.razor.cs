using Gwire.Models;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

/// <summary>
/// Handles for the bend points of a selected cable: dragging moves a bend point, the context menu makes it sharp or rounded
/// or removes it. Every change is one undoable <see cref="ChangeCableRouteAction"/>.
/// </summary>
public partial class CableBendPoints : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// The cable whose bend points are edited.
    /// </summary>
    [Parameter, EditorRequired]
    public CablePart CablePart { get; set; } = default!;

    /// <summary>
    /// Whether the cable is selected; the handles are shown only then.
    /// </summary>
    [Parameter]
    public bool IsSelected { get; set; }

    #endregion

    private ElementReference element;
    private readonly string elementId = $"cable-bends-{Guid.NewGuid():N}";

    /// <summary>
    /// Index of the bend point the context menu was opened on.
    /// </summary>
    private int? contextIndex;

    private int? draggedIndex;
    private long? dragPointerId;

    /// <summary>
    /// Pointer position in client coordinates when the drag started.
    /// </summary>
    private Point dragStartClient;

    private CableBendPoint dragStartPoint;

    /// <summary>
    /// All bend points before the drag, used for the undo action and to roll back a canceled drag.
    /// </summary>
    private CableBendPoint[] dragStartPoints = [];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("gwire.enablePointerCapture", element);
        }
    }

    /// <summary>
    /// Makes the bend point under the context menu rounded or sharp.
    /// </summary>
    private void ChangeBendStyle(bool isRounded)
    {
        if (contextIndex is not { } index || index >= CablePart.BendPoints.Count)
        {
            return;
        }

        var bends = CablePart.BendPoints.ToList();
        bends[index] = bends[index] with { IsRounded = isRounded };
        var action = new ChangeCableRouteAction(CablePart, CablePart.BendPoints, bends);
        if (action.HasChanges)
        {
            Context.ExecuteAction(action);
        }
    }

    /// <summary>
    /// Removes the bend point under the context menu.
    /// </summary>
    private void RemoveBendPoint()
    {
        if (contextIndex is not { } index || index >= CablePart.BendPoints.Count)
        {
            return;
        }

        var bends = CablePart.BendPoints.ToList();
        bends.RemoveAt(index);
        if (Context.ExecuteAction(new ChangeCableRouteAction(CablePart, CablePart.BendPoints, bends)))
        {
            contextIndex = null;
        }
    }

    /// <summary>
    /// Starts dragging a bend point and freezes the history until the drag ends.
    /// </summary>
    private void StartDrag(int index, PointerEventArgs eventArgs)
    {
        if (!IsSelected || eventArgs.Button != 0 || !eventArgs.IsPrimary || dragPointerId is not null)
        {
            return;
        }

        draggedIndex = index;
        dragPointerId = eventArgs.PointerId;
        dragStartClient = new Point(eventArgs);
        dragStartPoint = CablePart.BendPoints[index].Copy();
        dragStartPoints = CablePart.BendPoints.ToArray();
        Context.History.Freeze();
    }

    /// <summary>
    /// Moves the dragged bend point with the pointer, without recording an undoable action yet.
    /// </summary>
    private void MoveDraggedPoint(PointerEventArgs eventArgs)
    {
        if (dragPointerId != eventArgs.PointerId || draggedIndex is not { } index)
        {
            return;
        }

        var pointer = new Point(eventArgs);
        CablePart.BendPoints[index] = new CableBendPoint(dragStartPoint.X + (pointer.X - dragStartClient.X) / Context.State.Zoom,
            dragStartPoint.Y + (pointer.Y - dragStartClient.Y) / Context.State.Zoom, dragStartPoint.IsRounded);
        CablePart.NotifyChanged();
    }

    /// <summary>
    /// Finishes the drag and records the whole move as one undoable action.
    /// </summary>
    private void EndDrag(PointerEventArgs eventArgs)
    {
        if (dragPointerId != eventArgs.PointerId)
        {
            return;
        }

        MoveDraggedPoint(eventArgs);
        var action = new ChangeCableRouteAction(CablePart, dragStartPoints, CablePart.BendPoints);
        if (action.HasChanges)
        {
            Context.History.addRedoAction(action);
        }
        ResetDrag();
    }

    /// <summary>
    /// Cancels the drag and restores the bend points from before it.
    /// </summary>
    private void CancelDrag(PointerEventArgs eventArgs)
    {
        if (dragPointerId != eventArgs.PointerId)
        {
            return;
        }

        new ChangeCableRouteAction(CablePart, dragStartPoints, CablePart.BendPoints).Undo();
        ResetDrag();
    }

    /// <summary>
    /// Clears the drag state and unfreezes the history.
    /// </summary>
    private void ResetDrag()
    {
        draggedIndex = null;
        dragPointerId = null;
        dragStartPoints = [];
        Context.History.Unfreeze();
    }

    /// <summary>
    /// Cancels a drag still in progress, so the history does not stay frozen.
    /// </summary>
    public void Dispose()
    {
        if (dragPointerId is { } pointerId)
        {
            CancelDrag(new PointerEventArgs { PointerId = pointerId });
        }
    }
}
