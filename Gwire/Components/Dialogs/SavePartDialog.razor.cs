using Gwire.Models;
using Gwire.Pages;
using Gwire.Serialization;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Asks for a name and saves a copy of a part of the scheme locally under it. The part in the scheme does not change.
/// </summary>
public partial class SavePartDialog : ComponentBase, IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private MessageService MessageService { get; set; } = default!;

    [Inject]
    private ILogger<SavePartDialog> Logger { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// The part to save; the dialog is open while it is set.
    /// </summary>
    [Parameter]
    public CircuitPart? Part { get; set; }

    [Parameter]
    public EventCallback<CircuitPart?> PartChanged { get; set; }

    #endregion

    private string draftName = string.Empty;
    private ElementReference modalElement;
    private IJSObjectReference? module;
    private DotNetObjectReference<SavePartDialog>? receiver;
    private bool showRequested;
    private bool responding;

    public override async Task SetParametersAsync(ParameterView parameters)
    {
        var previousPart = Part;
        await base.SetParametersAsync(parameters);
        if (ReferenceEquals(previousPart, Part))
        {
            return;
        }

        if (Part is { } part)
        {
            draftName = part.Name;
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
            module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/part-text-modal.js");
            receiver ??= DotNetObjectReference.Create(this);
            if (Part is not null)
            {
                await module.InvokeVoidAsync("show", modalElement, receiver);
            }
        }
    }

    private Task SaveAsync() => RespondAsync(1);
    private Task CancelAsync() => RespondAsync(0);

    private async Task RespondAsync(int result)
    {
        if (!responding && Part is not null && module is not null)
        {
            responding = true;
            await module.InvokeVoidAsync("hide", modalElement, result);
        }
    }

    /// <summary>
    /// Called after the dialog has closed. Shows it again with the entered name when the user does not want to replace
    /// the part already saved under it.
    /// </summary>
    [JSInvokable]
    public async Task Complete(int result)
    {
        if (Part is not { } part)
        {
            return;
        }

        if (result == 1 && !await TrySavePartAsync(part, draftName.Trim()))
        {
            responding = false;
            showRequested = true;
            StateHasChanged();
            return;
        }
        await PartChanged.InvokeAsync(null);
    }

    /// <summary>
    /// Saves a copy of the part under the name after the confirmations of <see cref="LocalLibraryService.ConfirmSaveAsync"/>.
    /// </summary>
    /// <returns>False when the user does not want to replace the part saved under the name, or saving failed.</returns>
    private async Task<bool> TrySavePartAsync(CircuitPart part, string name)
    {
        try
        {
            if (!await GwireParts.LocalLibrary.ConfirmSaveAsync(LocalLibraryService.Parts,
                ObjectJsonSerializer.CreateFileName(name, "part"), null))
            {
                return false;
            }

            var copy = part.Clone();
            copy.Id = Guid.NewGuid();
            copy.Name = name;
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
