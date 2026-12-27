using Gwire.Models;

namespace Gwire.Services;

/// <summary>
/// A catalog part and where it is stored; the part itself does not know it.
/// </summary>
public class GwirePartInfo
{
    public CircuitPart Part { get; init; } = default!;

    /// <summary>
    /// The file name in the repository, or the unique file name of a part saved locally.
    /// </summary>
    public string File { get; init; } = string.Empty;

    /// <summary>
    /// Whether the part is saved locally; otherwise it is in the repository.
    /// </summary>
    public bool IsLocal { get; init; }
}
