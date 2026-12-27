using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Gwire.Models.Signal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

public partial class ConnectionPointRenderer : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private SignalTraceResult? SignalTrace { get; set; }

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter, EditorRequired]
    public ConnectionPoint Point { get; set; } = default!;

    [Parameter]
    public bool IsSelected { get; set; }

    #endregion

    private string PointClass => $"connection-point{(Point.IsHighlighted ? " connection-highlight" : "")}{(IsSelected ? " cable-selected" : "")}";

    private ElementReference element;
    private long? pointerId;
    private Point startClient;
    private Point startPosition;
    private bool wasDragged;
    private ConnectionPoint[] startConnections = [];
    private ConnectionPoint? originalConnection;
    private ConnectionPoint? connectionTarget;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("gwire.enablePointerCapture", element);
        }
    }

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

    private void UpdateConnectionTarget()
    {
        ConnectionPoint? target = null;
        var closestDistanceSquared = 20f * 20f;
        foreach (var part in Context.State.Circuit.Parts.OfType<CircuitPart>())
        {
            foreach (var candidate in part.Points)
            {
                var deltaX = Point.LocalPosition.X - (part.SchemePosition.X + candidate.LocalPosition.X);
                var deltaY = Point.LocalPosition.Y - (part.SchemePosition.Y + candidate.LocalPosition.Y);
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

    private void CancelGesture(PointerEventArgs args)
    {
        if (pointerId == args.PointerId)
        {
            RollBackGesture();
        }
    }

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

    public void Dispose() => RollBackGesture();
}
