using Gwire.Models;
using Gwire.Models.Base;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Moves one end of a cable, including the change of its connections.
/// </summary>
public sealed class MoveCablePointAction : IUndoableAction
{
    private readonly ConnectionPoint point;
    private readonly Point before;
    private readonly Point after;
    private readonly ConnectionPoint[] beforeConnections;
    private readonly ConnectionPoint[] afterConnections;

    /// <summary>
    /// Records a move that was already applied: the state before it is passed in, the state after it is read from the point.
    /// </summary>
    public MoveCablePointAction(ConnectionPoint point, Point before, IEnumerable<ConnectionPoint> beforeConnections)
    {
        this.point = point;
        this.before = before.Copy();
        after = point.LocalPosition.Copy();
        this.beforeConnections = beforeConnections.ToArray();
        afterConnections = point.ConnectionPoints.ToArray();
    }

    /// <summary>
    /// Whether the position or the connections differ; an action without changes is not worth recording.
    /// </summary>
    public bool HasChanges => !before.Equals(after) ||
        beforeConnections.Length != afterConnections.Length ||
        beforeConnections.Any(connection => !afterConnections.Contains(connection));

    public void Undo() => Restore(before, beforeConnections);
    public void Redo() => Restore(after, afterConnections);

    /// <summary>
    /// Replaces all connections of the point and moves it.
    /// </summary>
    private void Restore(Point position, ConnectionPoint[] connections)
    {
        foreach (var connection in point.ConnectionPoints.ToArray())
        {
            point.Disconnect(connection);
        }

        point.LocalPosition = position.Copy();
        foreach (var connection in connections)
        {
            point.Connect(connection);
        }
        point.Owner.NotifyChanged();
    }
}
