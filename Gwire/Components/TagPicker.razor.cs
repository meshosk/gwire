using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Gwire.Components;

/// <summary>
/// Shows the selected tags and lets the user add tags that exist in <see cref="AllTagsCollection"/>.
/// With <see cref="TextTerms"/> set it is a search filter: "#" suggests tags, any other text is added as a text term.
/// </summary>
public partial class TagPicker
{
    #region cascade&inject&params

    /// <summary>The selected tags. Changes are reported as a new list, so a parent can wrap them in an undoable edit.</summary>
    [Parameter, EditorRequired]
    public List<string> TargetCollection { get; set; } = default!;

    [Parameter]
    public EventCallback<List<string>> TargetCollectionChanged { get; set; }

    /// <summary>Every tag the user can choose from.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<string> AllTagsCollection { get; set; } = default!;

    /// <summary>The entered text terms, or null when only tags can be picked. Changes are reported as a new list.</summary>
    [Parameter]
    public List<string>? TextTerms { get; set; }

    [Parameter]
    public EventCallback<List<string>> TextTermsChanged { get; set; }

    #endregion

    private bool HasFilters => TargetCollection.Count > 0 || TextTerms is { Count: > 0 };

    private bool IsTagDraft => TextTerms is null || draft.StartsWith('#');

    private IReadOnlyList<string> AvailableTags => AllTagsCollection
        .Where(tag => !TargetCollection.Contains(tag, StringComparer.OrdinalIgnoreCase))
        .ToList();

    private IReadOnlyList<string> Suggestions => AvailableTags
        .Where(tag => tag.Contains((TextTerms is null ? draft : draft.TrimStart('#')).Trim(), StringComparison.OrdinalIgnoreCase))
        .Take(8)
        .ToList();

    private string OptionsId => $"{inputId}-options";

    private readonly string inputId = $"tag-picker-{Guid.NewGuid():N}";

    private string draft = string.Empty;

    private bool showSuggestions;

    private int activeSuggestionIndex;

    private void ResetSuggestions()
    {
        activeSuggestionIndex = 0;
        showSuggestions = IsTagDraft;
    }

    private void CloseSuggestions() => showSuggestions = false;

    private async Task HandleKeyDown(KeyboardEventArgs eventArgs)
    {
        if (eventArgs.Key == "Escape")
        {
            CloseSuggestions();
            return;
        }

        if (eventArgs.Key is not ("ArrowDown" or "ArrowUp" or "Enter"))
        {
            return;
        }

        if (!IsTagDraft)
        {
            if (eventArgs.Key == "Enter")
            {
                await AddTextTerm();
            }
            return;
        }

        var suggestions = Suggestions;
        if (suggestions.Count == 0)
        {
            return;
        }

        if (!showSuggestions)
        {
            ResetSuggestions();
            return;
        }

        switch (eventArgs.Key)
        {
            case "ArrowDown":
                activeSuggestionIndex = (activeSuggestionIndex + 1) % suggestions.Count;
                break;
            case "ArrowUp":
                activeSuggestionIndex = (activeSuggestionIndex + suggestions.Count - 1) % suggestions.Count;
                break;
            case "Enter":
                await AddTag(suggestions[Math.Clamp(activeSuggestionIndex, 0, suggestions.Count - 1)]);
                break;
        }
    }

    private async Task AddTag(string selected)
    {
        var tag = AvailableTags.FirstOrDefault(tag =>
            string.Equals(tag, selected, StringComparison.OrdinalIgnoreCase));
        if (tag is null)
        {
            return;
        }

        await TargetCollectionChanged.InvokeAsync([.. TargetCollection, tag]);
        ClearDraft();
    }

    private async Task AddTextTerm()
    {
        var term = draft.Trim();
        if (TextTerms is null || term.Length == 0)
        {
            return;
        }

        if (!TextTerms.Contains(term, StringComparer.OrdinalIgnoreCase))
        {
            await TextTermsChanged.InvokeAsync([.. TextTerms, term]);
        }
        ClearDraft();
    }

    private void ClearDraft()
    {
        draft = string.Empty;
        ResetSuggestions();
    }

    private Task RemoveTag(string tag)
    {
        var tags = TargetCollection.ToList();
        tags.Remove(tag);
        return TargetCollectionChanged.InvokeAsync(tags);
    }

    private Task RemoveTextTerm(string term) =>
        TextTermsChanged.InvokeAsync((TextTerms ?? []).Where(existing => existing != term).ToList());

    private async Task ClearFilters()
    {
        await TargetCollectionChanged.InvokeAsync([]);
        await TextTermsChanged.InvokeAsync([]);
        ClearDraft();
    }
}
