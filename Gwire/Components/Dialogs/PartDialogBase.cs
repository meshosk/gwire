using Gwire.Models;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs;

/// <summary>
/// A modal dialog that edits a draft of something of a scheme part: opens and closes with <see cref="Part"/> and keeps
/// the history frozen while open. A dialog only fills its draft and saves it.
/// </summary>
public abstract class PartDialogBase : ComponentBase, IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    protected CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// The part of the dialog; the dialog is open while it is set.
    /// </summary>
    [Parameter]
    public CircuitPart? Part { get; set; }

    [Parameter]
    public EventCallback<CircuitPart?> PartChanged { get; set; }

    #endregion

    /// <summary>
    /// The JavaScript module that shows and hides the modal.
    /// </summary>
    protected abstract string ModulePath { get; }

    protected ElementReference modalElement;
    protected bool responding;
    private IJSObjectReference? module;
    private DotNetObjectReference<PartDialogBase>? receiver;
    private bool showRequested;

    /// <summary>
    /// Fills the draft from the part when the dialog opens; the part is null when it closes.
    /// </summary>
    protected abstract void ResetDraft(CircuitPart? part);

    /// <summary>
    /// Saves the draft after the dialog was confirmed and has closed.
    /// </summary>
    /// <returns>False to show the dialog again with the same draft.</returns>
    protected abstract Task<bool> SaveDraftAsync(CircuitPart part);

    public override async Task SetParametersAsync(ParameterView parameters)
    {
        var previousPart = Part;
        await base.SetParametersAsync(parameters);
        if (ReferenceEquals(previousPart, Part))
        {
            return;
        }

        ResetDraft(Part);
        if (Part is not null)
        {
            responding = false;
            showRequested |= previousPart is null;
            if (previousPart is null)
            {
                Context.History.Freeze();
            }
        }
        else
        {
            showRequested = false;
            if (module is not null)
            {
                await module.InvokeVoidAsync("hide", modalElement, 0);
            }
            Context.History.Unfreeze();
        }
        StateHasChanged();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (showRequested)
        {
            showRequested = false;
            module ??= await JS.InvokeAsync<IJSObjectReference>("import", ModulePath);
            receiver ??= DotNetObjectReference.Create(this);
            if (Part is not null)
            {
                await module.InvokeVoidAsync("show", modalElement, receiver);
            }
        }
    }

    protected Task SaveAsync() => RespondAsync(1);
    protected Task CancelAsync() => RespondAsync(0);

    private async Task RespondAsync(int result)
    {
        if (!responding && Part is not null && module is not null)
        {
            responding = true;
            await module.InvokeVoidAsync("hide", modalElement, result);
        }
    }

    /// <summary>
    /// Called from JavaScript after the dialog has closed.
    /// </summary>
    [JSInvokable]
    public async Task Complete(int result)
    {
        if (Part is not { } part)
        {
            return;
        }

        if (result == 1 && !await SaveDraftAsync(part))
        {
            responding = false;
            showRequested = true;
            StateHasChanged();
            return;
        }
        await PartChanged.InvokeAsync(null);
    }

    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.InvokeVoidAsync("dispose", modalElement);
            await module.DisposeAsync();
        }
        receiver?.Dispose();
        if (Part is not null)
        {
            Context.History.Unfreeze();
        }
    }
}
