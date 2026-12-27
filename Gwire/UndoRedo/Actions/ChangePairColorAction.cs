using Gwire.Models;
using Gwire.Models.Pairs;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Changes the line color of a measurement pair.
/// </summary>
public sealed class ChangePairColorAction(SourceGroundPair pair, string before, string after) : IUndoableAction
{
    public void Undo() => pair.LineColor = before;
    public void Redo() => pair.LineColor = after;
}
