using Gwire.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs.SearchDialog;

/// <summary>
/// Searches a list by tags and text and returns the chosen item.
/// </summary>
public partial class SearchDialog<T>
{
    public SearchOptions<T> Options { get; set; } = new((_, _, _) => 0, _ => string.Empty);

    protected override string ModulePath => "./Components/Dialogs/SearchDialog/SearchDialog.razor.js";

    private readonly string titleId = $"search-title-{Guid.NewGuid():N}";
    private List<string> tags = [];
    private List<string> textTerms = [];
    private IReadOnlyList<T> results = [];
    private int? activeResultIndex;
    private bool focusRequested;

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

    private void UpdateResults() => results = tags.Count > 0 || textTerms.Count > 0
        ? Options.Items
            .Select(item => (Item: item, Score: Options.RelevanceFunc(item, tags, textTerms)))
            .Where(match => match.Score > 0)
            .OrderByDescending(match => match.Score)
            .Take(10)
            .Select(match => match.Item)
            .ToList()
        : Options.Items;
}
