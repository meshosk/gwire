using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Edits the values of a scheme part's pairs (resistance, capacitance, …) on drafts; Save applies all of them as one
/// undoable <see cref="ChangePairValuesAction"/>, Cancel changes nothing.
/// </summary>
public partial class PartValuesDialog : ComponentBase, IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter]
    public CircuitPart? Part { get; set; }

    [Parameter]
    public EventCallback<CircuitPart?> PartChanged { get; set; }

    #endregion

    private ConnectionPair[] drafts = [];
    private bool changed;
    private ElementReference modalElement;
    private IJSObjectReference? module;
    private DotNetObjectReference<PartValuesDialog>? receiver;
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
            drafts = part.ConnectionPairs.Select(pair => pair.CopyWithSamePoints()).ToArray();
            changed = false;
            responding = false;
            showRequested |= previousPart is null;
            if (previousPart is null)
            {
                Context.History.Freeze();
            }
        }
        else
        {
            drafts = [];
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
            module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/confirmation-modal.js");
            receiver ??= DotNetObjectReference.Create(this);
            if (Part is not null)
            {
                await module.InvokeVoidAsync("show", modalElement, receiver);
            }
        }
    }

    private static string GetTitle(ConnectionPair pair) =>
        string.IsNullOrWhiteSpace(pair.Name) ? pair.TypeName : $"{pair.TypeName} · {pair.Name}";

    private void ChangeDraft(Action change)
    {
        change();
        changed = true;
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

    [JSInvokable]
    public async Task Complete(int result)
    {
        if (Part is not { } part)
        {
            return;
        }

        if (result == 1 && changed)
        {
            // The dialog itself keeps the history frozen while open, so ExecuteAction would refuse.
            var action = new ChangePairValuesAction(part, part.ConnectionPairs.Zip(drafts).ToArray());
            action.Redo();
            Context.History.addRedoAction(action);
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
