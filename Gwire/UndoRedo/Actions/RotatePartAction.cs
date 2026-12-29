using Gwire.Models;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Rotates a part in the scheme around its center; the angles are in degrees.
/// </summary>
public class RotatePartAction(CircuitPart part, int before, int after) : IUndoableAction
{
    public void Undo() => part.RotateTo(before);
    public void Redo() => part.RotateTo(after);
}
