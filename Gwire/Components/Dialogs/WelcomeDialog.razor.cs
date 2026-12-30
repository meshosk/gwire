namespace Gwire.Components.Dialogs;

/// <summary>
/// Shows a welcome with a link to the wiki and the release notes of the running version.
/// </summary>
public partial class WelcomeDialog
{
    /// <summary>
    /// The running version, to which the notes belong, for example "2.3.0".
    /// </summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>
    /// The text of the GitHub release as HTML, or null when it is not available.
    /// </summary>
    public string? Notes { get; set; }
}
