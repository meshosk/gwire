using Gwire.Models;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Edits a text and returns the new one.
/// </summary>
public partial class PartTextDialog
{
    public string Text { get; set; } = string.Empty;

    protected override string ModulePath => "./js/part-text-modal.js";

    /// <summary>
    /// Whether the text is edited in a textarea, where Enter adds a line; in the single-line input it saves.
    /// </summary>
    private bool multiline;

    /// <summary>
    /// Opens a text that already has more lines as multiline, because the single-line input would drop its line breaks.
    /// </summary>
    public override Task<DialogResult<string>> ShowAsync()
    {
        multiline = Text.Contains('\n');
        return base.ShowAsync();
    }

    /// <summary>
    /// Switches the field; going back to a single line joins the lines with spaces.
    /// </summary>
    private void SetMultiline(bool value)
    {
        multiline = value;
        if (!multiline)
        {
            Text = Text.ReplaceLineEndings(" ");
        }
    }
}
