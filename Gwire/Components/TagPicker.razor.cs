using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Gwire.Components;

/// <summary>Shows the selected tags and lets the user add tags that exist in <see cref="AllTagsCollection"/>.</summary>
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

    #endregion

    private IReadOnlyList<string> AvailableTags => AllTagsCollection
        .Where(tag => !TargetCollection.Contains(tag, StringComparer.OrdinalIgnoreCase))
        .ToList();

    private IReadOnlyList<string> Suggestions => AvailableTags
        .Where(tag => tag.Contains(draft.Trim(), StringComparison.OrdinalIgnoreCase))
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
        showSuggestions = true;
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
        draft = string.Empty;
        ResetSuggestions();
    }

    private Task RemoveTag(string tag)
    {
        var tags = TargetCollection.ToList();
        tags.Remove(tag);
        return TargetCollectionChanged.InvokeAsync(tags);
    }
}
