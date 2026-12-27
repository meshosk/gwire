using Gwire.Models;
using Gwire.Models.Base;
using Gwire.UndoRedo.Actions;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Edits the values of a scheme part's pairs (resistance, capacitance, …) on drafts; Save applies all of them as one
/// undoable <see cref="ChangePairValuesAction"/>, Cancel changes nothing.
/// </summary>
public partial class PartValuesDialog
{
    protected override string ModulePath => "./js/confirmation-modal.js";

    private ConnectionPair[] drafts = [];
    private bool changed;

    protected override void ResetDraft(CircuitPart? part)
    {
        drafts = part?.ConnectionPairs.Select(pair => pair.CopyWithSamePoints()).ToArray() ?? [];
        changed = false;
    }

    private static string GetTitle(ConnectionPair pair) =>
        string.IsNullOrWhiteSpace(pair.Name) ? pair.TypeName : $"{pair.TypeName} · {pair.Name}";

    private void ChangeDraft(Action change)
    {
        change();
        changed = true;
    }

    protected override Task<bool> SaveDraftAsync(CircuitPart part)
    {
        if (changed)
        {
            // The dialog itself keeps the history frozen while open, so ExecuteAction would refuse.
            var action = new ChangePairValuesAction(part, part.ConnectionPairs.Zip(drafts).ToArray());
            action.Redo();
            Context.History.addRedoAction(action);
        }
        return Task.FromResult(true);
    }
}
