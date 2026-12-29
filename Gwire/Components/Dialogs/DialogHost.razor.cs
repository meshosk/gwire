using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Renders the dialogs opened through <see cref="Services.DialogService"/> above the page. Leaving the page cancels them.
/// </summary>
public partial class DialogHost : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    #endregion

    protected override void OnInitialized()
    {
        DialogService.Changed += StateHasChanged;
        Navigation.LocationChanged += HandleLocationChanged;
    }

    private void HandleLocationChanged(object? sender, LocationChangedEventArgs args) => DialogService.CancelAll();

    public void Dispose()
    {
        DialogService.Changed -= StateHasChanged;
        Navigation.LocationChanged -= HandleLocationChanged;
    }
}
