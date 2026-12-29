using Gwire.Models;
using Gwire.UndoRedo.Actions;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Shows the angle of a scheme part in whole degrees and rotates the part to the entered one.
/// </summary>
public partial class PartRotationDialog
{
    protected override string ModulePath => "./js/part-text-modal.js";

    private int draftRotation;

    protected override void ResetDraft(CircuitPart? part) => draftRotation = part?.SchemeRotation ?? 0;

    protected override Task<bool> SaveDraftAsync(CircuitPart part)
    {
        var before = part.SchemeRotation;
        part.RotateTo(draftRotation);
        if (part.SchemeRotation != before)
        {
            // The dialog itself keeps the history frozen while open, so ExecuteAction would refuse.
            Context.History.addRedoAction(new RotatePartAction(part, before, part.SchemeRotation));
        }
        return Task.FromResult(true);
    }
}
