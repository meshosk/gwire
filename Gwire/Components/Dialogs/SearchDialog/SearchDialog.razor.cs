using Gwire.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs.SearchDialog;

/// <summary>
/// Searches a list by source, tags, and text and returns the chosen item. Local items can be deleted from the list with
/// <see cref="SearchOptions{T}.DeleteFunc"/>.
/// </summary>
public partial class SearchDialog<T>
{
    public SearchOptions<T> Options { get; set; } = new((_, _, _) => 0, _ => string.Empty);

    protected override string ModulePath => "./Components/Dialogs/SearchDialog/SearchDialog.razor.js";

    private readonly string titleId = $"search-title-{Guid.NewGuid():N}";
    private List<string> tags = [];
    private List<string> textTerms = [];
    private SearchSource source = SearchSource.All;
    private IReadOnlyList<T> results = [];
    private int? activeResultIndex;
    private bool focusRequested;
    private bool deletingLock;

    public override Task<DialogResult<T>> ShowAsync()
    {
        UpdateResults();
        return base.ShowAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (focusRequested && module is not null)
        {
            focusRequested = false;
            await module.InvokeVoidAsync("focus", modalElement, activeResultIndex);
        }
    }

    [JSInvokable]
    public async Task HandleNavigationKey(string key, int? resultIndex)
    {
        if (responding)
        {
            return;
        }

        switch (key)
        {
            case "ArrowDown":
            case "ArrowUp":
                if (results.Count == 0)
                {
                    return;
                }

                activeResultIndex = activeResultIndex is { } current
                    ? Math.Clamp(current + (key == "ArrowDown" ? 1 : -1), 0, results.Count - 1)
                    : key == "ArrowDown" ? 0 : results.Count - 1;
                focusRequested = true;
                StateHasChanged();
                break;
            case "Enter":
                if (resultIndex is { } index && index >= 0 && index < results.Count)
                {
                    await CloseAsync(results[index]);
                }
                break;
            case "Escape":
                if (activeResultIndex is not null || resultIndex is not null)
                {
                    activeResultIndex = null;
                    focusRequested = true;
                    StateHasChanged();
                }
                else
                {
                    await CancelAsync();
                }
                break;
        }
    }

    private void HandleFilterChanged()
    {
        activeResultIndex = null;
        focusRequested = true;
        UpdateResults();
    }

    private void SelectSource(SearchSource selected)
    {
        source = selected;
        activeResultIndex = null;
        UpdateResults();
    }

    private async Task DeleteAsync(T item)
    {
        // A double click must not ask twice.
        if (deletingLock || Options.DeleteFunc is null)
        {
            return;
        }

        deletingLock = true;
        try
        {
            if (await Options.DeleteFunc(item))
            {
                HandleFilterChanged();
            }
        }
        finally
        {
            deletingLock = false;
        }
    }

    private bool IsLocal(T item) => Options.IsLocalFunc?.Invoke(item) == true;

    private void UpdateResults()
    {
        var items = Options.Items.Where(item => source == SearchSource.All || IsLocal(item) == (source == SearchSource.Local));
        results = tags.Count > 0 || textTerms.Count > 0
            ? items.Select(item => (Item: item, Score: Options.RelevanceFunc(item, tags, textTerms)))
                .Where(match => match.Score > 0)
                .OrderByDescending(match => match.Score)
                .Take(10)
                .Select(match => match.Item)
                .ToList()
            : items.ToList();
    }
}
