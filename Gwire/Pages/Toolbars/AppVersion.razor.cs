namespace Gwire.Pages.Toolbars;

/// <summary>
/// The version of the app from <c>Gwire.csproj</c>, at the right end of the second row of the editor toolbars.
/// </summary>
public partial class AppVersion
{
    public static string Version { get; } = typeof(AppVersion).Assembly.GetName().Version?.ToString(3) ?? string.Empty;
}
