using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs;

public partial class RepositoryLoadingDialog : ComponentBase, IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Parameter]
    public string? Error { get; set; }

    [Parameter]
    public EventCallback LoadRequested { get; set; }

    [Parameter]
    public EventCallback ContinueRequested { get; set; }

    #endregion

    private ElementReference modalElement;
    private IJSObjectReference? modal;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            modal = await JS.InvokeAsync<IJSObjectReference>("bootstrap.Modal.getOrCreateInstance", modalElement);
            await modal.InvokeVoidAsync("show");
            await LoadRequested.InvokeAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (modal is not null)
        {
            await modal.InvokeVoidAsync("hide");
            await modal.InvokeVoidAsync("dispose");
            await modal.DisposeAsync();
        }
    }
}
