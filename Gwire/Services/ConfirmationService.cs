using Gwire.Components.Dialogs;
using Gwire.Models;

namespace Gwire.Services;

public sealed class ConfirmationService(DialogService dialogs)
{
    /// <summary>Whether a confirmation is open.</summary>
    public bool IsShown => dialogLock.CurrentCount == 0;

    private readonly SemaphoreSlim dialogLock = new(1, 1);
    private ConfirmationDialog? openDialog;

    /// <summary>Shows a question with the buttons Yes and No and waits for the answer; closing it any other way is a cancel with the value NO.</summary>
    public Task<DialogResult<ConfirmationResult>> ShowAsync(string title, string text) => ShowAsync(title, text, false);

    /// <summary>Shows a notice with only an OK button and waits until it is closed.</summary>
    public Task ShowNoticeAsync(string title, string text) => ShowAsync(title, text, true);

    private async Task<DialogResult<ConfirmationResult>> ShowAsync(string title, string text, bool isNotice)
    {
        await dialogLock.WaitAsync();
        try
        {
            return await dialogs.OpenAsync<ConfirmationDialog, ConfirmationResult>(dialog =>
            {
                dialog.Title = title;
                dialog.Text = text;
                dialog.IsNotice = isNotice;
                openDialog = dialog;
            });
        }
        finally
        {
            openDialog = null;
            dialogLock.Release();
        }
    }

    /// <summary>Answers the open confirmation from code instead of a click.</summary>
    public Task AnswerAsync(ConfirmationResult result) => openDialog?.AnswerAsync(result) ?? Task.CompletedTask;
}
