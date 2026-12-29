using Gwire.Components.Dialogs;
using Gwire.Models;
using Microsoft.AspNetCore.Components;

namespace Gwire.Services;

/// <summary>
/// Opens dialogs over the whole app; <see cref="DialogHost"/> in the layout renders them.
/// </summary>
public class DialogService
{
    /// <summary>
    /// The open dialogs, the last one on top.
    /// </summary>
    public IReadOnlyList<RenderFragment> Dialogs => dialogs;

    public bool IsOpen => dialogs.Count > 0;

    private readonly List<RenderFragment> dialogs = [];

    /// <summary>
    /// Raised when a dialog is opened or closed.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Opens a dialog and waits until it is closed.
    /// </summary>
    /// <param name="setup">Sets the input of the dialog before it is shown.</param>
    public async Task<DialogResult<TResult>> OpenAsync<TDialog, TResult>(Action<TDialog> setup)
        where TDialog : IComponent, IDialog<TResult>
    {
        var rendered = new TaskCompletionSource<TDialog>(TaskCreationOptions.RunContinuationsAsynchronously);
        RenderFragment fragment = builder =>
        {
            builder.OpenComponent<TDialog>(0);
            builder.AddComponentReferenceCapture(1, instance => rendered.TrySetResult((TDialog)instance));
            builder.CloseComponent();
        };

        dialogs.Add(fragment);
        Changed?.Invoke();
        var dialog = await rendered.Task;
        setup(dialog);
        var result = await dialog.ShowAsync();
        dialogs.Remove(fragment);
        Changed?.Invoke();
        return result;
    }

    /// <summary>
    /// Closes all open dialogs as canceled.
    /// </summary>
    public void CancelAll()
    {
        // A removed dialog reports the cancel when it is disposed.
        dialogs.Clear();
        Changed?.Invoke();
    }
}
