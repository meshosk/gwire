using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Gwire.Models.Signal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

/// <summary>
/// Draws one connection point and handles its pointer gestures: dragging a point of a part moves the whole part, dragging an
/// end of a cable moves that end and connects it to the nearest part point, and a click in signal mode toggles the signal popup.
/// </summary>
public partial class ConnectionPointRenderer : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    /// <summary>
    /// The traced signal in signal mode, otherwise null; a click opens the signal popup only when it is set.
    /// </summary>
    [CascadingParameter]
    private SignalTraceResult? SignalTrace { get; set; }

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// The drawn point.
    /// </summary>
    [Parameter, EditorRequired]
    public ConnectionPoint Point { get; set; } = default!;

    /// <summary>
    /// Whether the cable the point belongs to is selected.
    /// </summary>
    [Parameter]
    public bool IsSelected { get; set; }

    #endregion

    private string PointClass => $"connection-point{(Point.IsHighlighted ? " connection-highlight" : "")}{(IsSelected ? " cable-selected" : "")}";

    /// <summary>
    /// Shown as the tooltip: the label of the part point, for a cable end the label of the part point it is connected to.
    /// </summary>
    private string? Label => (Point.Owner is CircuitPart ? Point : Point.ConnectionPoints.FirstOrDefault(connected => connected.Owner is CircuitPart))?.Label;

    private ElementReference element;

    /// <summary>
    /// The pointer that started the gesture; null when none is in progress.
    /// </summary>
    private long? pointerId;

    /// <summary>
    /// Pointer position in client coordinates when the gesture started.
    /// </summary>
    private Point startClient;

    /// <summary>
    /// Position before the drag: of the part for a part point, of the point itself for a cable end.
    /// </summary>
    private Point startPosition;

    /// <summary>
    /// Set once the pointer moves more than 2 px; until then the gesture is a click.
    /// </summary>
    private bool wasDragged;

    /// <summary>
    /// Connections of the cable end before the drag.
    /// </summary>
    private ConnectionPoint[] startConnections = [];

    /// <summary>
    /// The part point the cable end was connected to before the drag; it wins when another point is equally close.
    /// </summary>
    private ConnectionPoint? originalConnection;

    /// <summary>
    /// The highlighted part point the cable end connects to when it is dropped.
    /// </summary>
    private ConnectionPoint? connectionTarget;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("gwire.enablePointerCapture", element);
        }
    }

    /// <summary>
    /// Remembers where the gesture started; it becomes a drag only in <see cref="MoveGesture"/>.
    /// </summary>
    private void StartGesture(PointerEventArgs args)
    {
        if (args.Button != 0 || !args.IsPrimary || pointerId is not null)
        {
            return;
        }

        wasDragged = false;
        if (Context.History.IsFrozen)
        {
            return;
        }

        pointerId = args.PointerId;
        startClient = new Point(args);
    }

    /// <summary>
    /// Moves the part or the cable end with the pointer. The first move over 2 px starts the drag: it freezes the history and
    /// disconnects the cable end from its part point.
    /// </summary>
    private void MoveGesture(PointerEventArgs args)
    {
        if (pointerId != args.PointerId)
        {
            return;
        }

        var deltaX = (float)args.ClientX - startClient.X;
        var deltaY = (float)args.ClientY - startClient.Y;
        if (!wasDragged)
        {
            if (Context.History.IsFrozen || (MathF.Abs(deltaX) <= 2 && MathF.Abs(deltaY) <= 2))
            {
                return;
            }

            startPosition = Point.Owner is CircuitPart part ? part.SchemePosition.Copy() : Point.LocalPosition.Copy();
            wasDragged = true;
            Context.History.Freeze();
            if (Point.Owner is CablePart)
            {
                startConnections = Point.ConnectionPoints.ToArray();
                originalConnection = startConnections.FirstOrDefault(connection => connection.Owner is CircuitPart);
                if (originalConnection is not null)
                {
                    Point.Disconnect(originalConnection);
                }
            }
        }

        var position = new Point(startPosition.X + deltaX / Context.State.Zoom, startPosition.Y + deltaY / Context.State.Zoom);
        if (Point.Owner is CircuitPart circuitPart)
        {
            circuitPart.MoveTo(position);
        }
        else
        {
            Point.LocalPosition = position;
            UpdateConnectionTarget();
            Point.Owner.NotifyChanged();
        }
    }

    /// <summary>
    /// Finishes the gesture: a click toggles the signal popup in signal mode, a drag connects the cable end to its target and
    /// records the whole move as one undoable action.
    /// </summary>
    private Task EndGesture(PointerEventArgs args)
    {
        if (pointerId != args.PointerId)
        {
            return Task.CompletedTask;
        }

        try
        {
            MoveGesture(args);
            if (!wasDragged)
            {
                return SignalTrace is not null && !Context.History.IsFrozen ? ToggleSignalPopup() : Task.CompletedTask;
            }

            if (Point.Owner is CircuitPart part)
            {
                if (!startPosition.Equals(part.SchemePosition))
                {
                    Context.History.addRedoAction(new MovePartAction(part, startPosition, part.SchemePosition.Copy()));
                }
            }
            else
            {
                if (connectionTarget is not null)
                {
                    Point.Connect(connectionTarget);
                }
                var action = new MoveCablePointAction(Point, startPosition, startConnections);
                if (action.HasChanges)
                {
                    Context.History.addRedoAction(action);
                }
            }
            return Task.CompletedTask;
        }
        finally
        {
            ResetGesture();
        }
    }

    /// <summary>
    /// Closes the signal popup open at this spot (this point or a point connected to it), or opens one for this point.
    /// </summary>
    private Task ToggleSignalPopup() => Context.ChangeState(state =>
    {
        var spot = state.OpenSignalPopups.FindIndex(open => ReferenceEquals(open, Point)
            || Point.ConnectionPoints.Any(connected => ReferenceEquals(connected, open)));
        if (spot >= 0)
        {
            state.OpenSignalPopups.RemoveAt(spot);
        }
        else
        {
            state.OpenSignalPopups.Add(Point);
        }
    });

    /// <summary>
    /// Finds the nearest part point within 20 units of the dragged cable end and highlights both.
    /// </summary>
    private void UpdateConnectionTarget()
    {
        ConnectionPoint? target = null;
        var closestDistanceSquared = 20f * 20f;
        foreach (var part in Context.State.Circuit.Parts.OfType<CircuitPart>())
        {
            foreach (var candidate in part.Points)
            {
                var position = candidate.GetSchemePosition();
                var deltaX = Point.LocalPosition.X - position.X;
                var deltaY = Point.LocalPosition.Y - position.Y;
                var distanceSquared = deltaX * deltaX + deltaY * deltaY;
                if (distanceSquared <= closestDistanceSquared &&
                    (target is null || distanceSquared < closestDistanceSquared || ReferenceEquals(candidate, originalConnection)))
                {
                    closestDistanceSquared = distanceSquared;
                    target = candidate;
                }
            }
        }

        if (!ReferenceEquals(connectionTarget, target))
        {
            connectionTarget?.IsHighlighted = false;
            connectionTarget = target;
            connectionTarget?.IsHighlighted = true;
        }
        Point.IsHighlighted = connectionTarget is not null;
    }

    /// <summary>
    /// Rolls the gesture back when the browser cancels its pointer.
    /// </summary>
    private void CancelGesture(PointerEventArgs args)
    {
        if (pointerId == args.PointerId)
        {
            RollBackGesture();
        }
    }

    /// <summary>
    /// Clears the gesture state and, after a drag, unfreezes the history.
    /// </summary>
    private void ResetGesture()
    {
        pointerId = null;
        if (!wasDragged)
        {
            return;
        }

        try
        {
            if (Point.Owner is CablePart)
            {
                connectionTarget?.IsHighlighted = false;
                Point.IsHighlighted = false;
                connectionTarget = null;
                originalConnection = null;
                startConnections = [];
            }
        }
        finally
        {
            Context.History.Unfreeze();
        }
    }

    /// <summary>
    /// Returns the part or the cable end, with its connections, to the state before the gesture.
    /// </summary>
    private void RollBackGesture()
    {
        if (pointerId is null)
        {
            return;
        }

        try
        {
            if (wasDragged && Point.Owner is CircuitPart part)
            {
                part.MoveTo(startPosition);
            }
            else if (wasDragged)
            {
                new MoveCablePointAction(Point, startPosition, startConnections).Undo();
            }
        }
        finally
        {
            ResetGesture();
        }
    }

    /// <summary>
    /// Rolls back a gesture still in progress, so the history does not stay frozen.
    /// </summary>
    public void Dispose() => RollBackGesture();
}
