using Gwire.Models;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Asks a yes or no question, or only informs. Opened through <see cref="Services.ConfirmationService"/>.
/// </summary>
public partial class ConfirmationDialog
{
    public string Title { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Whether the dialog only informs and has a single OK button.
    /// </summary>
    public bool IsNotice { get; set; }

    /// <summary>
    /// Closes the dialog with the answer.
    /// </summary>
    public Task AnswerAsync(ConfirmationResult answer) => CloseAsync(answer);
}
