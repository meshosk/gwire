using Microsoft.AspNetCore.Components;

namespace Gwire.Pages;

public partial class Home : ComponentBase
{
    #region cascade&inject&params

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    #endregion

    protected override void OnInitialized() => Navigation.NavigateTo("?page=scheme-editor", replace: true);
}
