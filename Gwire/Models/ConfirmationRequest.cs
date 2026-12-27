namespace Gwire.Models;

public sealed class ConfirmationRequest(string title, string text)
{
    private readonly TaskCompletionSource<ConfirmationResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Title { get; } = title;
    public string Text { get; } = text;

    /// <summary>Whether the dialog only informs and has a single OK button.</summary>
    public bool IsNotice { get; init; }

    internal Task<ConfirmationResult> Result => completion.Task;
    internal void Complete(ConfirmationResult result) => completion.TrySetResult(result);
}
