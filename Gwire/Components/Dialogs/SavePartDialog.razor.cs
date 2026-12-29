using Gwire.Models;
using Gwire.Serialization;
using Gwire.Services;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Asks for a name and saves a copy of a part of the scheme locally under it. The part in the scheme does not change.
/// </summary>
public partial class SavePartDialog
{
    #region cascade&inject&params

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private MessageService MessageService { get; set; } = default!;

    [Inject]
    private ILogger<SavePartDialog> Logger { get; set; } = default!;

    #endregion

    protected override string ModulePath => "./js/part-text-modal.js";

    private string draftName = string.Empty;

    protected override void ResetDraft(CircuitPart? part) => draftName = part?.Name ?? string.Empty;

    /// <summary>
    /// Saves a copy of the part under the name after the confirmations of <see cref="LocalLibraryService.ConfirmSaveAsync"/>.
    /// </summary>
    /// <returns>False when the user does not want to replace the part saved under the name, or saving failed.</returns>
    protected override async Task<bool> SaveDraftAsync(CircuitPart part)
    {
        var name = draftName.Trim();
        try
        {
            if (!await GwireParts.LocalLibrary.ConfirmSaveAsync(LocalLibraryService.Parts,
                ObjectJsonSerializer.CreateFileName(name, "part"), null))
            {
                return false;
            }

            var copy = part.Clone();
            copy.Name = name;
            // The rotation belongs to the scheme.
            copy.SchemeRotation = 0;
            await GwireParts.SavePartAsync(copy);
            MessageService.Show("Part saved", $"Part saved locally as '{name}'.", MessageType.Success);
            return true;
        }
        catch (IOException exception)
        {
            Logger.LogError(exception, "Saving the part locally failed.");
            MessageService.Show("Part not saved", "The part could not be saved. The storage may be full or not available.", MessageType.Danger);
            return false;
        }
    }
}
