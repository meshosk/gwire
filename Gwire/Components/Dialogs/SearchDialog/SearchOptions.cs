namespace Gwire.Components.Dialogs.SearchDialog;

/// <summary>
/// What <see cref="SearchDialog{T}"/> searches and how.
/// </summary>
/// <param name="relevanceFunc">Relevance of an item for the searched tags and text terms; 0 hides it.</param>
/// <param name="textFunc">Text shown for an item.</param>
public class SearchOptions<T>(Func<T, IEnumerable<string>, IEnumerable<string>, int> relevanceFunc, Func<T, string> textFunc)
{
    public string Title { get; init; } = "Search";
    public IReadOnlyList<T> Items { get; init; } = [];
    public IReadOnlyList<string> AvailableTags { get; init; } = [];

    /// <summary>
    /// Whether an item is saved locally; otherwise it is in the online catalog. Null hides the sources in the dialog.
    /// </summary>
    public Func<T, bool>? IsLocalFunc { get; init; }

    /// <summary>
    /// Asks the user and deletes a local item; returns whether it was deleted. Null hides the delete buttons.
    /// </summary>
    public Func<T, Task<bool>>? DeleteFunc { get; init; }

    public Func<T, IEnumerable<string>, IEnumerable<string>, int> RelevanceFunc { get; } = relevanceFunc;
    public Func<T, string> TextFunc { get; } = textFunc;
}
