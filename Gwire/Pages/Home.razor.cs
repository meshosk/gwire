using Microsoft.AspNetCore.Components;

namespace Gwire.Pages;

public partial class Home : ComponentBase
{
    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    protected override void OnInitialized() => Navigation.NavigateTo("?page=scheme-editor", replace: true);
}
