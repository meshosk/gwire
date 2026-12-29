using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Displayers;

/// <summary>
/// A notice with a spinner that blocks the app while something runs. It asks nothing and returns nothing, so it is not a dialog.
/// </summary>
public partial class LoadingNotice
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Parameter]
    public bool Visible { get; set; }

    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;

    #endregion

    private readonly string titleId = $"loading-notice-title-{Guid.NewGuid():N}";
    private readonly string textId = $"loading-notice-text-{Guid.NewGuid():N}";
    private ElementReference element;
    private bool isShown;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (isShown != Visible)
        {
            isShown = Visible;
            await JS.InvokeVoidAsync(Visible ? "gwire.showLoadingNotice" : "gwire.hideLoadingNotice", element);
        }
    }
}
