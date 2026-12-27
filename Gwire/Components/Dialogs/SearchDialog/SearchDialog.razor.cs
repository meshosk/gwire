using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs.SearchDialog;

public partial class SearchDialog : ComponentBase, IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Parameter, EditorRequired]
    public SearchOptions Options { get; set; } = default!;

    [Parameter]
    public bool Visible { get; set; }

    [Parameter]
    public EventCallback<bool> VisibleChanged { get; set; }

    #endregion

    private IReadOnlyList<string> TagSuggestions => draftValue.StartsWith('#')
        ? Options.AvailableTags
            .Where(tag => !Options.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            .Where(tag => tag.Contains(draftValue[1..].Trim(), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList()
        : [];

    private readonly string titleId = $"search-title-{Guid.NewGuid():N}";
    private readonly string inputId = $"search-input-{Guid.NewGuid():N}";
    private readonly string suggestionsId = $"search-tags-{Guid.NewGuid():N}";
    private ElementReference modalElement;
    private IJSObjectReference? module;
    private DotNetObjectReference<SearchDialog>? receiver;
    private IReadOnlyList<SearchItem> results = [];
    private SearchItem? selectedMatch;
    private int? activeResultIndex;
    private bool focusRequested;
    private string draftValue = string.Empty;
    private bool showTagSuggestions;
    private int activeTagSuggestionIndex;
    private bool responding;
    private bool showRequested;

    public override async Task SetParametersAsync(ParameterView parameters)
    {
        var previousVisible = Visible;
        await base.SetParametersAsync(parameters);
        if (previousVisible == Visible)
        {
            return;
        }

        showRequested = Visible;
        if (Visible)
        {
            responding = false;
            selectedMatch = null;
            ClearFilters();
        }
        else if (module is not null)
        {
            await module.InvokeVoidAsync("hide", modalElement, 0);
        }
    }

    protected override void OnInitialized() => UpdateResults();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (showRequested)
        {
            showRequested = false;
            try
            {
                module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./Components/Dialogs/SearchDialog/SearchDialog.razor.js");
                receiver ??= DotNetObjectReference.Create(this);
                await module.InvokeVoidAsync("show", modalElement, receiver);
            }
            catch
            {
                Options.Cancel();
                throw;
            }
        }

        if (focusRequested && Visible && module is not null)
        {
            focusRequested = false;
            await module.InvokeVoidAsync("focus", modalElement, activeResultIndex);
        }
    }

    [JSInvokable]
    public async Task HandleNavigationKey(string key, int? resultIndex)
    {
        if (responding || !Visible)
        {
            return;
        }

        switch (key)
        {
            case "ArrowDown":
            case "ArrowUp":
                if (showTagSuggestions)
                {
                    var suggestions = TagSuggestions;
                    if (suggestions.Count > 0)
                    {
                        activeTagSuggestionIndex = (activeTagSuggestionIndex +
                            (key == "ArrowDown" ? 1 : -1) + suggestions.Count) % suggestions.Count;
                        StateHasChanged();
                    }
                    return;
                }

                if (results.Count == 0)
                {
                    return;
                }

                activeResultIndex = activeResultIndex is { } current
                    ? Math.Clamp(current + (key == "ArrowDown" ? 1 : -1), 0, results.Count - 1)
                    : key == "ArrowDown" ? 0 : results.Count - 1;
                CloseTagSuggestions();
                focusRequested = true;
                StateHasChanged();
                break;
            case "Enter":
                if (resultIndex is { } index && index >= 0 && index < results.Count)
                {
                    await SelectAsync(results[index]);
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

    private void UpdateResults()
    {
        activeResultIndex = null;
        focusRequested = Visible && !showRequested;
        var hasFilters = Options.Tags.Count > 0 || Options.TextTerms.Count > 0;
        results = hasFilters
            ? Options.TextItems
                .Select(item => (Item: item, Score: item.Relevance(Options.Tags, Options.TextTerms)))
                .Where(match => match.Score > 0)
                .OrderByDescending(match => match.Score)
                .Take(10)
                .Select(match => match.Item)
                .ToList()
            : Options.TextItems;
        StateHasChanged();
    }

    private void ResetTagSuggestions()
    {
        activeResultIndex = null;
        activeTagSuggestionIndex = 0;
        showTagSuggestions = draftValue.StartsWith('#');
    }

    private void CloseTagSuggestions() => showTagSuggestions = false;

    private void HandleKeyDown(KeyboardEventArgs args)
    {
        if (responding || args.Key != "Enter")
        {
            return;
        }

        if (draftValue.StartsWith('#'))
        {
            var suggestions = TagSuggestions;
            if (suggestions.Count > 0)
            {
                AddTag(suggestions[Math.Clamp(activeTagSuggestionIndex, 0, suggestions.Count - 1)]);
            }
        }
        else
        {
            var term = draftValue.Trim();
            if (term.Length == 0)
            {
                return;
            }

            if (!Options.TextTerms.Contains(term, StringComparer.OrdinalIgnoreCase))
            {
                Options.TextTerms.Add(term);
            }
            ClearInput();
        }
    }

    private void AddTag(string tag)
    {
        if (responding || !TagSuggestions.Contains(tag, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        Options.Tags.Add(tag);
        ClearInput();
    }

    private void ClearInput()
    {
        draftValue = string.Empty;
        CloseTagSuggestions();
        activeTagSuggestionIndex = 0;
        UpdateResults();
    }

    private void ClearFilters()
    {
        Options.Tags.Clear();
        Options.TextTerms.Clear();
        ClearInput();
    }

    private void RemoveTag(string tag)
    {
        Options.Tags.Remove(tag);
        activeTagSuggestionIndex = 0;
        UpdateResults();
    }

    private void RemoveTextTerm(string term)
    {
        Options.TextTerms.Remove(term);
        UpdateResults();
    }

    private async Task SelectAsync(SearchItem match)
    {
        if (responding || module is null)
        {
            return;
        }

        selectedMatch = match;
        responding = true;
        await module.InvokeVoidAsync("hide", modalElement, 1);
    }

    private async Task CancelAsync()
    {
        if (!responding && module is not null)
        {
            responding = true;
            await module.InvokeVoidAsync("hide", modalElement, 0);
        }
    }

    [JSInvokable]
    public async Task Complete(int result)
    {
        await VisibleChanged.InvokeAsync(false);
        if (result == 1 && selectedMatch is { } match)
        {
            Options.Select(match);
        }
        else
        {
            Options.Cancel();
        }
        selectedMatch = null;
        responding = true;
    }

    public async ValueTask DisposeAsync()
    {
        Options.Cancel();
        if (module is not null)
        {
            await module.InvokeVoidAsync("dispose", modalElement);
            await module.DisposeAsync();
        }
        receiver?.Dispose();
    }
}
