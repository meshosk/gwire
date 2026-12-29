namespace Gwire.Components.Dialogs;

/// <summary>
/// Says why the repository was not loaded. Returns true to load it again; a cancel continues without it.
/// </summary>
public partial class RepositoryErrorDialog
{
    public string Error { get; set; } = string.Empty;
}
