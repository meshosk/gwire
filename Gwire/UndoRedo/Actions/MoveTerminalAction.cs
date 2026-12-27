using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Moves a terminal of a measurement pair, including the change of the point it is attached to. The terminal is detached
/// before it moves, because an attached terminal follows its point.
/// </summary>
public sealed class MoveTerminalAction(SourceGroundPair pair, CircuitPart terminal,
    IReadOnlyList<SourceGroundPair> pairs, Point before, Point after,
    ConnectionPoint? beforeAttachment, ConnectionPoint? afterAttachment) : IUndoableAction
{
    private readonly MovePartAction movement = new(terminal, before, after);

    public void Undo()
    {
        pair.AttachTo(terminal, null, pairs);
        movement.Undo();
        pair.AttachTo(terminal, beforeAttachment, pairs);
    }

    public void Redo()
    {
        pair.AttachTo(terminal, null, pairs);
        movement.Redo();
        pair.AttachTo(terminal, afterAttachment, pairs);
    }
}
