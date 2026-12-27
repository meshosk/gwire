using Gwire.Models;
using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// The part editor canvas: connection lines, points, the part's text and the pairs' value texts over
/// <see cref="Components.PartSvgBackground"/>. Dragging a point or a text moves only a preview; the model changes once,
/// on pointer up.
/// </summary>
public partial class PartEditorCanvas
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    #endregion

    /// <summary>
    /// False when undo or redo replaced the edited part during the drag; the drag is then dropped on pointer up.
    /// </summary>
    private bool IsDraggedPartEdited => ReferenceEquals(draggedPart, Context.Model.EditedPart);

    /// <summary>
    /// Index of the States sidebar tab; only there do canvas clicks toggle connection group membership.
    /// </summary>
    private const int StatesTabIndex = 2;

    /// <summary>
    /// The edited part when the drag started.
    /// </summary>
    private CircuitPart? draggedPart;

    private ConnectionPoint? draggedPoint;

    private long? valueDragPointerId;

    /// <summary>
    /// The pair whose value text is dragged; null while the part's own text is dragged.
    /// </summary>
    private ConnectionPair? draggedValuePair;

    private Point dragOffset;

    /// <summary>
    /// Preview position of the dragged point or text. The model changes only when the drag ends.
    /// </summary>
    private Point dragPosition;

    private bool pointWasDragged;

    private Task StartPointDrag(ConnectionPoint point, PointerEventArgs eventArgs)
    {
        if (draggedPoint is not null || valueDragPointerId is not null)
        {
            return Task.CompletedTask;
        }

        draggedPart = Context.Model.EditedPart;
        draggedPoint = point;
        var pointer = new Point(eventArgs);
        dragOffset = new Point(pointer.X - point.LocalPosition.X, pointer.Y - point.LocalPosition.Y);
        dragPosition = point.LocalPosition;
        pointWasDragged = false;
        return Context.Select(editor => editor.SelectedPointInEditor = point);
    }

    /// <summary>
    /// Starts dragging the part's text (pair null) or a pair's value text; the position is the center of the text.
    /// </summary>
    private void StartValueDrag(ConnectionPair? pair, PointerEventArgs eventArgs)
    {
        if (draggedPoint is not null || valueDragPointerId is not null || eventArgs.Button != 0 || !eventArgs.IsPrimary)
        {
            return;
        }

        draggedPart = Context.Model.EditedPart;
        draggedValuePair = pair;
        valueDragPointerId = eventArgs.PointerId;
        var start = pair?.ValuePosition ?? draggedPart.ValuePosition;
        var pointer = new Point(eventArgs);
        dragOffset = new Point(pointer.X - start.X, pointer.Y - start.Y);
        dragPosition = start;
    }

    /// <summary>
    /// Moves only the drag preview; the model is changed in <see cref="EndPointDrag"/>.
    /// </summary>
    private void MoveDraggedItem(PointerEventArgs eventArgs)
    {
        if (valueDragPointerId is not null)
        {
            if (valueDragPointerId == eventArgs.PointerId)
            {
                var pointer = new Point(eventArgs);
                dragPosition = new Point(pointer.X - dragOffset.X, pointer.Y - dragOffset.Y);
            }
            return;
        }

        if (draggedPoint is not null)
        {
            var pointer = new Point(eventArgs);
            var nextPosition = new Point(pointer.X - dragOffset.X, pointer.Y - dragOffset.Y);
            pointWasDragged |= MathF.Abs(nextPosition.X - draggedPoint.LocalPosition.X) > 2 ||
                MathF.Abs(nextPosition.Y - draggedPoint.LocalPosition.Y) > 2;
            dragPosition = nextPosition;
        }
    }

    /// <summary>
    /// Ends a drag with one undoable change: the new position of the text or the point. A point click
    /// without dragging toggles the point's membership in the active connection group while the States tab is open.
    /// Nothing is changed when undo or redo replaced the part, or Delete removed the point or the pair, during the drag.
    /// </summary>
    private async Task EndPointDrag(PointerEventArgs eventArgs)
    {
        if (valueDragPointerId is not null)
        {
            if (valueDragPointerId == eventArgs.PointerId)
            {
                MoveDraggedItem(eventArgs);
                var valuePosition = dragPosition;
                var pair = draggedValuePair;
                var isPartEdited = IsDraggedPartEdited;
                ResetPointDrag();
                if (pair is null && isPartEdited)
                {
                    await Context.ChangeModel(editor => editor.EditedPart.ValuePosition = valuePosition);
                }
                else if (pair is not null && isPartEdited && Context.Model.EditedPart.ConnectionPairs.Contains(pair))
                {
                    await Context.ChangeModel(editor => pair.ValuePosition = valuePosition);
                }
            }
            return;
        }

        if (draggedPoint is not { } point)
        {
            return;
        }

        var wasDragged = pointWasDragged;
        var position = dragPosition;
        ResetPointDrag();
        if (!Context.Model.EditedPart.Points.Contains(point))
        {
            return;
        }

        if (wasDragged)
        {
            await Context.ChangeModel(editor => point.LocalPosition = position);
        }
        else if (Context.Model.ActiveTabIndex == StatesTabIndex && Context.Model.ActiveConnectionGroup is { } group)
        {
            await Context.TogglePointInGroup(group, point);
        }
    }

    /// <summary>
    /// Drops the drag preview; the model was not changed during the drag.
    /// </summary>
    private void CancelPointDrag(PointerEventArgs eventArgs)
    {
        if (valueDragPointerId is null || valueDragPointerId == eventArgs.PointerId)
        {
            ResetPointDrag();
        }
    }

    private void ResetPointDrag()
    {
        draggedPart = null;
        draggedPoint = null;
        valueDragPointerId = null;
        draggedValuePair = null;
        dragOffset = new Point();
        dragPosition = new Point();
        pointWasDragged = false;
    }

    /// <summary>
    /// Drawn position of a point: the drag preview for the dragged point, otherwise its model position.
    /// </summary>
    private Point PositionOf(ConnectionPoint point) =>
        pointWasDragged && ReferenceEquals(point, draggedPoint) ? dragPosition : point.LocalPosition;

    /// <summary>
    /// Drawn center of the part's text (pair null) or a pair's value text: the drag preview while it is dragged,
    /// otherwise the model position.
    /// </summary>
    private Point ValuePositionOf(ConnectionPair? pair) =>
        valueDragPointerId is not null && IsDraggedPartEdited && ReferenceEquals(pair, draggedValuePair)
            ? dragPosition
            : pair?.ValuePosition ?? Context.Model.EditedPart.ValuePosition;

    private string PointClass(ConnectionPoint point) =>
        ReferenceEquals(point, Context.Model.SelectedPointInEditor) ? "connection-point is-selected" : "connection-point";
}
