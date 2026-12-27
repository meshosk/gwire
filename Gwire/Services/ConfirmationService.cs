using Gwire.Models;

namespace Gwire.Services;

public sealed class ConfirmationService
{
    /// <summary>Whether a confirmation is open.</summary>
    public bool IsShown => dialogLock.CurrentCount == 0;

    private readonly SemaphoreSlim dialogLock = new(1, 1);

    public event Action<ConfirmationRequest>? ConfirmationShown;

    /// <summary>Raised by <see cref="AnswerAsync"/>; the dialog closes with the result, as if its button was clicked.</summary>
    public event Func<ConfirmationResult, Task>? AnswerRequested;

    /// <summary>Shows a question with the buttons Yes and No and waits for the answer.</summary>
    public Task<ConfirmationResult> ShowAsync(string title, string text) => ShowAsync(new ConfirmationRequest(title, text));

    /// <summary>Shows a notice with only an OK button and waits until it is closed.</summary>
    public Task ShowNoticeAsync(string title, string text) => ShowAsync(new ConfirmationRequest(title, text) { IsNotice = true });

    private async Task<ConfirmationResult> ShowAsync(ConfirmationRequest request)
    {
        await dialogLock.WaitAsync();
        try
        {
            var show = ConfirmationShown
                ?? throw new InvalidOperationException("No confirmation modal is available.");
            show(request);
            return await request.Result;
        }
        finally
        {
            dialogLock.Release();
        }
    }

    /// <summary>Answers the open confirmation from code instead of a click.</summary>
    public Task AnswerAsync(ConfirmationResult result) => AnswerRequested?.Invoke(result) ?? Task.CompletedTask;
}
