using Gwire.Models;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs;

/// <summary>
/// A modal dialog opened with <see cref="DialogService.OpenAsync"/>: gets its input in properties and returns the result or a
/// cancel. It does not change anything itself; the code that waits for the result does.
/// </summary>
public abstract class DialogBase<TResult> : ComponentBase, IDialog<TResult>, IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    protected IJSRuntime JS { get; set; } = default!;

    #endregion

    /// <summary>
    /// The JavaScript module that shows and hides the modal.
    /// </summary>
    protected virtual string ModulePath => "./js/confirmation-modal.js";

    protected ElementReference modalElement;

    /// <summary>
    /// Whether the dialog is closing after an answer.
    /// </summary>
    protected bool responding;

    /// <summary>
    /// The module from <see cref="ModulePath"/>; null until the dialog is shown.
    /// </summary>
    protected IJSObjectReference? module;

    private readonly TaskCompletionSource<DialogResult<TResult>> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DialogResult<TResult> result = new(default, true);
    private DotNetObjectReference<DialogBase<TResult>>? receiver;
    private bool showRequested;
    private bool disposed;

    public virtual Task<DialogResult<TResult>> ShowAsync()
    {
        // The modal opens after the render, so it already shows the input.
        showRequested = true;
        StateHasChanged();
        return completion.Task;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!showRequested)
        {
            return;
        }

        showRequested = false;
        var imported = await JS.InvokeAsync<IJSObjectReference>("import", ModulePath);
        if (disposed)
        {
            await imported.DisposeAsync();
            return;
        }

        module = imported;
        receiver = DotNetObjectReference.Create(this);
        await module.InvokeVoidAsync("show", modalElement, receiver);
    }

    /// <summary>
    /// Closes the dialog and returns the value.
    /// </summary>
    protected Task CloseAsync(TResult value) => HideAsync(new DialogResult<TResult>(value, false));

    protected Task CancelAsync() => HideAsync(new DialogResult<TResult>(default, true));

    private async Task HideAsync(DialogResult<TResult> answer)
    {
        if (!responding && module is not null)
        {
            responding = true;
            result = answer;
            await module.InvokeVoidAsync("hide", modalElement);
        }
    }

    /// <summary>
    /// Called from JavaScript after the dialog has closed, also with Esc or a click next to it, which cancel.
    /// </summary>
    [JSInvokable]
    public void Complete() => completion.TrySetResult(result);

    /// <summary>
    /// Reports a cancel when the dialog is removed while open.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        disposed = true;
        completion.TrySetResult(new DialogResult<TResult>(default, true));
        if (module is not null)
        {
            await module.InvokeVoidAsync("dispose", modalElement);
            await module.DisposeAsync();
        }
        receiver?.Dispose();
    }
}
