using Gwire.Models;
using Gwire.Models.Pairs;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Adds a measurement pair to the scheme editor.
/// </summary>
public sealed class AddSourceGroundPairAction(List<SourceGroundPair> pairs, SourceGroundPair pair) : IUndoableAction
{
    private readonly int index = pairs.Count;

    public void Undo() => pairs.Remove(pair);
    public void Redo() => pairs.Insert(Math.Min(index, pairs.Count), pair);
}
