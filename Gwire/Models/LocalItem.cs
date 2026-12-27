namespace Gwire.Models;

/// <summary>
/// A part or scheme saved locally, as it is stored in IndexedDB.
/// </summary>
public class LocalItem
{
    /// <summary>
    /// The unique key: the file name created from the name, as for an export.
    /// </summary>
    public string File { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public List<string> Tags { get; set; } = [];

    /// <summary>
    /// The exported JSON, or null when only the information was read.
    /// </summary>
    public string? Content { get; set; }
}
