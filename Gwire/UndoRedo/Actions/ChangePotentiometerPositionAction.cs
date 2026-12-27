using Gwire.Models;
using Gwire.Models.Pairs;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Turns a potentiometer to another position (percent).
/// </summary>
public class ChangePotentiometerPositionAction(CircuitPart part, Potentiometer potentiometer, int after) : IUndoableAction
{
    private readonly int before = potentiometer.Position;

    public void Undo() => Restore(before);

    public void Redo() => Restore(after);

    private void Restore(int position)
    {
        potentiometer.Position = position;
        part.NotifyChanged();
    }
}
