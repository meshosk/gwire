using Gwire.Models;
using Gwire.UndoRedo.Actions;

namespace Gwire.Components.Dialogs;

public partial class PartTextDialog
{
    protected override string ModulePath => "./js/part-text-modal.js";

    private string draftValue = string.Empty;

    protected override void ResetDraft(CircuitPart? part) => draftValue = part?.CustomTextValue ?? string.Empty;

    protected override Task<bool> SaveDraftAsync(CircuitPart part)
    {
        if (part.CustomTextValue is not null && part.CustomTextValue != draftValue)
        {
            // The dialog itself keeps the history frozen while open, so ExecuteAction would refuse.
            var action = new ChangePartValueAction(part, draftValue);
            action.Redo();
            Context.History.addRedoAction(action);
        }
        return Task.FromResult(true);
    }
}
