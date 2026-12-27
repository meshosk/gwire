namespace Gwire.Models;

/// <summary>
/// The part or scheme opened last in its editor, stored in IndexedDB to open it again after a reload.
/// </summary>
public class LastOpenedItem
{
    /// <summary>
    /// The editor it belongs to: "part" or "scheme".
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// The file name of the local item or of the repository file.
    /// </summary>
    public string File { get; set; } = string.Empty;

    /// <summary>
    /// Whether it was saved locally; otherwise it came from the repository.
    /// </summary>
    public bool IsLocal { get; set; }
}
