using Gwire.Services;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.Toolbars;

/// <summary>
/// The version of the app from <c>Gwire.csproj</c> and the date and size of the loaded repository, at the right end of the
/// second row of the editor toolbars. Shows a notice when the repository has newer data.
/// </summary>
public partial class AppVersion : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    #endregion

    public static string Version { get; } = typeof(AppVersion).Assembly.GetName().Version?.ToString(3) ?? string.Empty;

    /// <summary>
    /// The date and the number of parts and schemes of the loaded repository, without the local ones; empty until it is loaded.
    /// </summary>
    private string RepositoryInfo => GwireParts.Loaded.IsCompleted
        ? $"DB {GwireParts.RepositoryUpdated?.ToLocalTime().ToString("d.M.yyyy ")}" +
            $"({GwireParts.Parts.Count(part => !part.IsLocal)} parts, {GwireParts.Schemes.Count(scheme => !scheme.IsLocal)} schemes)"
        : string.Empty;

    protected override void OnInitialized() => GwireParts.Changed += StateHasChanged;

    public void Dispose() => GwireParts.Changed -= StateHasChanged;
}
