using Gwire.Models;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

public partial class CableBendPoints : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter, EditorRequired]
    public CablePart CablePart { get; set; } = default!;

    [Parameter]
    public bool IsSelected { get; set; }

    #endregion

    private ElementReference element;
    private readonly string elementId = $"cable-bends-{Guid.NewGuid():N}";
    private int? contextIndex;
    private int? draggedIndex;
    private long? dragPointerId;
    private Point dragStartClient;
    private CableBendPoint dragStartPoint;
    private CableBendPoint[] dragStartPoints = [];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("gwire.enablePointerCapture", element);
        }
    }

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

    private void CancelDrag(PointerEventArgs eventArgs)
    {
        if (dragPointerId != eventArgs.PointerId)
        {
            return;
        }

        new ChangeCableRouteAction(CablePart, dragStartPoints, CablePart.BendPoints).Undo();
        ResetDrag();
    }

    private void ResetDrag()
    {
        draggedIndex = null;
        dragPointerId = null;
        dragStartPoints = [];
        Context.History.Unfreeze();
    }

    public void Dispose()
    {
        if (dragPointerId is { } pointerId)
        {
            CancelDrag(new PointerEventArgs { PointerId = pointerId });
        }
    }
}
