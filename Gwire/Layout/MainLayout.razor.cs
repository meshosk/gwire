using Gwire.Components.Dialogs;
using Gwire.Pages.Toolbars;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gwire.Layout;

public partial class MainLayout
{
    #region cascade&inject&params

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Inject]
    private HttpClient HttpClient { get; set; } = default!;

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

        if (!canUseApp)
        {
            // Before the page is rendered, because its first navigation would close the dialog.
            await ShowWelcomeAsync();
        }
        canUseApp = true;
    }

    /// <summary>
    /// Shows a welcome with the notes of the GitHub release of the running version, once per version. Without the notes
    /// the very first start shows only the welcome; after a change of the version nothing is shown and the next start
    /// tries it again.
    /// </summary>
    private async Task ShowWelcomeAsync()
    {
        try
        {
            var seenVersion = await GwireParts.LocalLibrary.GetSeenVersionAsync();
            if (seenVersion == AppVersion.Version)
            {
                return;
            }

            var notes = await LoadReleaseNotesAsync();
            if (seenVersion is not null && notes is null)
            {
                return;
            }

            await DialogService.OpenAsync<WelcomeDialog, bool>(dialog =>
            {
                dialog.Version = AppVersion.Version;
                dialog.Notes = notes;
            });
            await GwireParts.LocalLibrary.SetSeenVersionAsync(AppVersion.Version);
        }
        catch (IOException exception)
        {
            Logger.LogWarning(exception, "The last seen version could not be read or remembered.");
        }
    }

    /// <summary>
    /// Downloads the notes of the GitHub release of the running version as HTML, which GitHub creates from the Markdown and
    /// sanitizes; null when there are none or they are not available.
    /// </summary>
    private async Task<string?> LoadReleaseNotesAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://api.github.com/repos/meshosk/gwire/releases/tags/v{AppVersion.Version}");
            request.Headers.Accept.ParseAdd("application/vnd.github.html+json");
            using var response = await HttpClient.SendAsync(request, timeout.Token);
            response.EnsureSuccessStatusCode();
            var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(timeout.Token);
            return string.IsNullOrWhiteSpace(release?.BodyHtml) ? null : release.BodyHtml;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or TaskCanceledException)
        {
            Logger.LogWarning(exception, "The release notes of version {Version} could not be loaded.", AppVersion.Version);
            return null;
        }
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

    /// <summary>
    /// The part of the GitHub API response that is shown.
    /// </summary>
    private record GitHubRelease([property: JsonPropertyName("body_html")] string? BodyHtml);
}
