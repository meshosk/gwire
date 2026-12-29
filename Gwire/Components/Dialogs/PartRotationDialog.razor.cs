namespace Gwire.Components.Dialogs;

/// <summary>
/// Edits an angle in whole degrees and returns the entered one.
/// </summary>
public partial class PartRotationDialog
{
    public int Rotation { get; set; }

    protected override string ModulePath => "./js/part-text-modal.js";
}
