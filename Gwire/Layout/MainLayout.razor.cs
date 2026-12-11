using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Gwire.Layout;

public partial class MainLayout : IDisposable
{
    private bool canUseApp;
    private bool showRepositoryLoading = true;
    private string? repositoryError;

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private ILogger<MainLayout> Logger { get; set; } = default!;

    [Inject]
    private AiBridgeService AiBridge { get; set; } = default!;

    private string AiBridgeButtonClass => AiBridge.Status switch
    {
        AiBridgeStatus.Connected => "btn-success",
        AiBridgeStatus.Connecting => "btn-outline-warning",
        _ => "btn-outline-secondary"
    };

    private string AiBridgeTitle => AiBridge.Status switch
    {
        AiBridgeStatus.Connected => "AI bridge: connected to the Gwire MCP server (click to disconnect)",
        AiBridgeStatus.Connecting => "AI bridge: waiting for the Gwire MCP server (click to stop)",
        _ => "AI bridge: off (click to connect to the Gwire MCP server)"
    };

    protected override void OnInitialized() => AiBridge.Changed += StateHasChanged;

    private async Task LoadRepositoryAsync()
    {
        repositoryError = null;
        StateHasChanged();
        try
        {
            await GwireParts.InitializeAsync();
            canUseApp = true;
            showRepositoryLoading = false;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or IOException or JsonException or TaskCanceledException)
        {
            Logger.LogError(exception, "Repository data could not be loaded.");
            repositoryError = canUseApp
                ? "Repository data could not be refreshed. Check your connection and try again, or continue using the previously loaded data."
                : "Repository data could not be loaded. Check your connection and try again, or continue without the repository and import a scheme from a JSON file.";
        }
    }

    private void ReloadRepository()
    {
        if (showRepositoryLoading)
        {
            return;
        }

        repositoryError = null;
        showRepositoryLoading = true;
    }

    private void ContinueWithoutRepository()
    {
        canUseApp = true;
        showRepositoryLoading = false;
    }

    public void Dispose() => AiBridge.Changed -= StateHasChanged;
}
