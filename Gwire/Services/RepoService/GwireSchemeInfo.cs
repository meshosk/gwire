using System.Text.Json.Serialization;

namespace Gwire.Services;

/// <summary>
/// Search metadata for a scheme without loading its contents.
/// </summary>
public sealed class GwireSchemeInfo
{
    public string File { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public List<string> Tags { get; set; } = [];

    /// <summary>
    /// Whether the scheme is saved locally; otherwise it is in the repository.
    /// </summary>
    [JsonIgnore]
    public bool IsLocal { get; set; }
}
