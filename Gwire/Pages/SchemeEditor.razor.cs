using Gwire.Components.Dialogs;
using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Serialization;
using Gwire.Services;
using Gwire.Services.AiBridge;
using Gwire.UndoRedo;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Pages;

/// <summary>
/// The scheme editor page: creates the cascaded <see cref="CascadingSchemeEditorContext"/> and lays out the toolbar,
/// the details panel, and the canvas with its context menu, and runs the edits made in dialogs. Also handles the keyboard shortcuts and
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

    [Inject]
    private DialogService DialogService { get; set; } = default!;

    [Inject]
    private MessageService MessageService { get; set; } = default!;

    [Inject]
    private ILogger<SchemeEditor> Logger { get; set; } = default!;

    [CascadingParameter(Name = "ReloadRepository")]
    public EventCallback ReloadRepository { get; set; }

    #endregion

    /// <summary>
    /// If present, this file will be searched in the repository and opened in the scheme editor after the repository has been loaded.
    /// </summary>
    [SupplyParameterFromQuery(Name = "open-json")]
    public string? OpenJson { get; set; }

    private SchemeEditorState State => EditorStateService.SchemeEditor;

    /// <summary>
    /// Cascaded to the toolbar, the details panel and the renderers. Its <see cref="CascadingSchemeEditorContext.ChangeState"/>
    /// re-renders this page and every component that takes it.
    /// </summary>
    private CascadingSchemeEditorContext editorContext = default!;

    private DotNetObjectReference<SchemeEditor>? shortcutReference;

    protected override void OnInitialized()
    {
        editorContext = new CascadingSchemeEditorContext(State, UndoRedoService.getHistory(HistoryIds.SchemeEditor),
            DialogService, GwireParts, EventCallback.Factory.Create(this, StateHasChanged));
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

    private async Task EditTextAsync(CircuitPart part)
    {
        var result = await OpenDialogFrozenAsync<PartTextDialog, string>(dialog => dialog.Text = part.CustomTextValue ?? string.Empty);
        if (!result.WasCanceled && result.Value is { } text && text != part.CustomTextValue)
        {
            editorContext.ExecuteAction(new ChangePartValueAction(part, text));
        }
    }

    private async Task EditValuesAsync(CircuitPart part)
    {
        var result = await OpenDialogFrozenAsync<PartValuesDialog, IReadOnlyList<ConnectionPair>>(dialog =>
            dialog.Pairs = part.ConnectionPairs.Select(pair => pair.CopyWithSamePoints()).ToArray());
        if (!result.WasCanceled && result.Value is { } pairs)
        {
            editorContext.ExecuteAction(new ChangePairValuesAction(part, part.ConnectionPairs.Zip(pairs).ToArray()));
        }
    }

    private async Task RotatePartAsync(CircuitPart part)
    {
        var result = await OpenDialogFrozenAsync<PartRotationDialog, int>(dialog => dialog.Rotation = part.SchemeRotation);
        // 360 or -360 more is the same angle, so it is not a change.
        if (!result.WasCanceled && (result.Value - part.SchemeRotation) % 360 != 0)
        {
            editorContext.ExecuteAction(new RotatePartAction(part, part.SchemeRotation, result.Value));
        }
    }

    /// <summary>
    /// Opens a dialog that edits a part and keeps the history frozen until it is closed.
    /// </summary>
    private async Task<DialogResult<TResult>> OpenDialogFrozenAsync<TDialog, TResult>(Action<TDialog> setup)
        where TDialog : IComponent, IDialog<TResult>
    {
        editorContext.History.Freeze();
        try
        {
            return await DialogService.OpenAsync<TDialog, TResult>(setup);
        }
        finally
        {
            editorContext.History.Unfreeze();
        }
    }

    /// <summary>
    /// Asks for a name and saves a copy of the part locally under it; asks again when the copy was not saved. The part in
    /// the scheme does not change.
    /// </summary>
    private async Task SavePartLocallyAsync(CircuitPart part)
    {
        editorContext.History.Freeze();
        try
        {
            var name = part.Name;
            do
            {
                var result = await DialogService.OpenAsync<SavePartDialog, string>(dialog => dialog.PartName = name);
                if (result.WasCanceled || result.Value is null)
                {
                    return;
                }
                name = result.Value;
            }
            while (!await SavePartCopyAsync(part, name));
        }
        finally
        {
            editorContext.History.Unfreeze();
        }
    }

    /// <summary>
    /// Saves a copy of the part under the name after the confirmations of <see cref="LocalLibraryService.ConfirmSaveAsync"/>.
    /// </summary>
    /// <returns>False when the user does not want to replace the part saved under the name, or saving failed.</returns>
    private async Task<bool> SavePartCopyAsync(CircuitPart part, string name)
    {
        try
        {
            if (!await GwireParts.LocalLibrary.ConfirmSaveAsync(LocalLibraryService.Parts,
                ObjectJsonSerializer.CreateFileName(name, "part"), null))
            {
                return false;
            }

            var copy = part.Clone();
            copy.Name = name;
            // The rotation belongs to the scheme.
            copy.SchemeRotation = 0;
            await GwireParts.SavePartAsync(copy);
            MessageService.Show("Part saved", $"Part saved locally as '{name}'.", MessageType.Success);
            return true;
        }
        catch (IOException exception)
        {
            Logger.LogError(exception, "Saving the part locally failed.");
            MessageService.Show("Part not saved", "The part could not be saved. The storage may be full or not available.", MessageType.Danger);
            return false;
        }
    }

    private async Task ToggleSourceGroundPairAsync() =>
        await editorContext.ToggleSourceGroundPair(await JS.InvokeAsync<Point>("gwire.getSchemeCenter", editorContext.EditorElement));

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
