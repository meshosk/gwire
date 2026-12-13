using Gwire.Models;
using Gwire.Models.Base;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Changes the values of a part's pairs (resistance, capacitance, …) at once; each change is a pair and a copy
/// holding its new values.
/// </summary>
public class ChangePairValuesAction(CircuitPart part, IReadOnlyList<(ConnectionPair Pair, ConnectionPair After)> changes)
    : IUndoableAction
{
    private readonly IReadOnlyList<ConnectionPair> before = changes.Select(change => change.Pair.CopyWithSamePoints()).ToArray();

    public void Undo()
    {
        for (var index = 0; index < changes.Count; index++)
        {
            changes[index].Pair.CopyValuesFrom(before[index]);
        }
        part.NotifyChanged();
    }

    public void Redo()
    {
        foreach (var (pair, after) in changes)
        {
            pair.CopyValuesFrom(after);
        }
        part.NotifyChanged();
    }
}
