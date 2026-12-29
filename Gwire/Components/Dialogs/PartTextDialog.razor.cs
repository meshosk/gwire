namespace Gwire.Components.Dialogs;

/// <summary>
/// Edits a text and returns the new one.
/// </summary>
public partial class PartTextDialog
{
    public string Text { get; set; } = string.Empty;

    protected override string ModulePath => "./js/part-text-modal.js";
}
