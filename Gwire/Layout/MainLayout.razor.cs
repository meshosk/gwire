using Gwire.Components.Dialogs;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Gwire.Layout;

public partial class MainLayout
{
    #region cascade&inject&params

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Inject]
    private ILogger<MainLayout> Logger { get; set; } = default!;

    #endregion

    private bool canUseApp;
    private bool isLoadingRepository;

    protected override Task OnInitializedAsync() => LoadRepositoryAsync();

    /// <summary>
    /// Loads the repository, again as long as it fails and the user wants to retry.
    /// </summary>
    private async Task LoadRepositoryAsync()
    {
        if (isLoadingRepository)
        {
            return;
        }

        while (!await TryLoadRepositoryAsync())
        {
            var result = await DialogService.OpenAsync<RepositoryErrorDialog, bool>(dialog => dialog.Error = canUseApp
                ? "Repository data could not be refreshed. Check your connection and try again, or continue using the previously loaded data."
                : "Repository data could not be loaded. Check your connection and try again, or continue without the repository and import a scheme from a JSON file.");
            if (result.WasCanceled)
            {
                break;
            }
        }
        canUseApp = true;
    }

    private async Task<bool> TryLoadRepositoryAsync()
    {
        isLoadingRepository = true;
        StateHasChanged();
        try
        {
            await GwireParts.InitializeAsync();
            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or IOException or JsonException or TaskCanceledException)
        {
            Logger.LogError(exception, "Repository data could not be loaded.");
            return false;
        }
        finally
        {
            isLoadingRepository = false;
            StateHasChanged();
        }
    }
}
