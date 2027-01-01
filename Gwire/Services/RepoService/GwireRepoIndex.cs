using System.Text.Json.Serialization;

namespace Gwire.Services;


/// <summary>
/// Represents the structure of the index.json file in the Gwire parts catalog repository.
/// </summary>
public sealed class GwireRepoIndex
{
    public string Tags { get; set; } = string.Empty;

    [JsonPropertyName("partsDir")]
    public string PartsDirectory { get; set; } = string.Empty;

    public string PartsIndex { get; set; } = string.Empty;

    [JsonPropertyName("schemesDir")]
    public string SchemesDirectory { get; set; } = string.Empty;

    public string SchemesIndex { get; set; } = string.Empty;

    /// <summary>
    /// When the indexes of the repository were rebuilt last; null when the file does not contain it.
    /// </summary>
    public DateTimeOffset? Updated { get; set; }
}
