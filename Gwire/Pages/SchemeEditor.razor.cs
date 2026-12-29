using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Services;
using Gwire.Services.AiBridge;
using Gwire.UndoRedo;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Pages;

/// <summary>
/// The scheme editor page: creates the cascaded <see cref="CascadingSchemeEditorContext"/> and lays out the toolbar,
/// the details panel, the canvas with its context menu, and the dialogs. Also handles the keyboard shortcuts and
/// the zoom and viewport reported by <c>scheme-pan.js</c>.
/// </summary>
public partial class SchemeEditor : ComponentBase, IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private EditorStateService EditorStateService { get; set; } = default!;

    [Inject]
    private UndoRedoService UndoRedoService { get; set; } = default!;

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private AiBridgeService AiBridge { get; set; } = default!;

    [CascadingParameter(Name = "ReloadRepository")]
    public EventCallback ReloadRepository { get; set; }

    #endregion

    /// <summary>
    /// If present, this file will be searched in the repository and opened in the scheme editor after the repository has been loaded.
    /// </summary>
    [SupplyParameterFromQuery(Name = "open-json")]
    public string? OpenJson { get; set; }

    private SchemeEditorState State => EditorStateService.SchemeEditor;

    private CircuitPart? editedTextPart;
    private CircuitPart? editedValuesPart;
    private CircuitPart? rotatedPart;
    private CircuitPart? savedPart;

    /// <summary>
    /// Cascaded to the toolbar, the details panel, the renderers and the dialogs. Its <see cref="CascadingSchemeEditorContext.ChangeState"/>
    /// re-renders this page and every component that takes it.
    /// </summary>
    private CascadingSchemeEditorContext editorContext = default!;

    private DotNetObjectReference<SchemeEditor>? shortcutReference;

    protected override void OnInitialized()
    {
        editorContext = new CascadingSchemeEditorContext(State, UndoRedoService.getHistory(HistoryIds.SchemeEditor),
            GwireParts.CreatePartSearchOptions("Add part"), GwireParts, EventCallback.Factory.Create(this, StateHasChanged));
        editorContext.History.Changed += HandleHistoryChanged;
        GwireParts.Changed += HandleRepositoryChanged;
        AiBridge.CommandExecuted += StateHasChanged;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            shortcutReference = DotNetObjectReference.Create(this);
            await JS.InvokeVoidAsync("gwire.enableUndoRedoShortcuts", editorContext.EditorElement, shortcutReference);
            await JS.InvokeVoidAsync("gwire.enableSchemePan", editorContext.EditorElement, shortcutReference,
                new { zoom = State.Zoom, x = State.ViewportX, y = State.ViewportY, panEnabled = State.PanEnabled });
            await JS.InvokeVoidAsync("gwire.enablePointTooltip", editorContext.EditorElement);
        }
    }

    private void HandleRepositoryChanged() => StateHasChanged();

    private void HandleHistoryChanged() => StateHasChanged();

    [JSInvokable]
    public void HandleHistoryShortcut(bool redo)
    {
        if (redo)
        {
            editorContext.History.Redo();
        }
        else
        {
            editorContext.History.Undo();
        }
    }

    [JSInvokable]
    public bool HandleZoomChanged(float zoom)
    {
        // Drawing a cable freezes the history, but does not depend on the zoom.
        if (editorContext.History.IsFrozen && editorContext.DrawnCable is null)
        {
            return false;
        }

        State.Zoom = Math.Clamp(zoom, 0.2f, 2f);
        StateHasChanged();
        return true;
    }

    [JSInvokable]
    public void HandleViewportChanged(float x, float y, bool panEnabled)
    {
        State.ViewportX = x;
        State.ViewportY = y;
        State.PanEnabled = panEnabled;
    }

    [JSInvokable]
    public void DeleteSelectedPart() => DeletePart(State.SelectedPart);

    private void DeletePart(BaseCircuitPart? part)
    {
        if (part is not null && State.Circuit.Parts.Contains(part))
        {
            editorContext.ExecuteAction(new RemovePartAction(State.Circuit, State, part));
        }
    }

    private void DuplicatePart(CircuitPart part)
    {
        if (!State.Circuit.Parts.Contains(part))
        {
            return;
        }

        var duplicate = part.Clone();
        duplicate.ResetStates();
        AddPartAction.AssignCoilColors(State.Circuit, duplicate);
        duplicate.SchemePosition = new Point(part.SchemePosition.X + 50, part.SchemePosition.Y + 50);
        if (editorContext.ExecuteAction(new AddPartAction(State.Circuit, State, duplicate)))
        {
            State.SelectedPart = duplicate;
        }
    }

    private void ClearSelection() => State.SelectedPart = null;

    private void SetPartSelection(BaseCircuitPart part, bool isSelected)
    {
        if (isSelected && State.Circuit.Parts.Contains(part))
        {
            State.SelectedPart = part;
        }
        else if (ReferenceEquals(State.SelectedPart, part))
        {
            State.SelectedPart = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        editorContext.History.Changed -= HandleHistoryChanged;
        GwireParts.Changed -= HandleRepositoryChanged;
        AiBridge.CommandExecuted -= StateHasChanged;
        if (shortcutReference is not null)
        {
            await JS.InvokeVoidAsync("gwire.disablePointTooltip", editorContext.EditorElement);
            await JS.InvokeVoidAsync("gwire.disableSchemePan", editorContext.EditorElement);
            await JS.InvokeVoidAsync("gwire.disableUndoRedoShortcuts", editorContext.EditorElement);
            shortcutReference.Dispose();
        }
    }
}
