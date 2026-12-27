using Gwire.Models;
using Gwire.Services;
using Gwire.UndoRedo;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// The part editor page: creates the cascaded <see cref="CascadingPartEditorContext"/> and lays out the toolbar,
/// the sidebar tabs, and the canvas. Also handles the Ctrl+Z/Y and Delete shortcuts.
/// </summary>
public partial class PartEditor : ComponentBase, IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private EditorStateService EditorStateService { get; set; } = default!;

    [Inject]
    private UndoRedoService UndoRedoService { get; set; } = default!;

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [CascadingParameter(Name = "ReloadRepository")]
    public EventCallback ReloadRepository { get; set; }

    #endregion

    /// <summary>
    /// The edited part and the selection; change them only through <see cref="editorContext"/>.
    /// </summary>
    private PartEditorState Model => editorContext.Model;

    /// <summary>
    /// Replaced by "New part" so the sidebar tabs are created again.
    /// </summary>
    private object partTabsKey = new();

    /// <summary>
    /// Cascaded to the toolbar, the sidebar tabs and the canvas. Its changes re-render this page and every component that takes it.
    /// </summary>
    private CascadingPartEditorContext editorContext = default!;

    /// <summary>
    /// The root editor DOM element passed to JavaScript interop.
    /// </summary>
    private ElementReference editorElement;

    /// <summary>
    /// Allows JavaScript keyboard shortcuts to invoke the editor's .NET handlers.
    /// </summary>
    private DotNetObjectReference<PartEditor>? shortcutReference;

    protected override void OnInitialized()
    {
        editorContext = new CascadingPartEditorContext(EditorStateService.PartEditor,
            UndoRedoService.getHistory(HistoryIds.PartEditor), GwireParts,
            EventCallback.Factory.Create(this, StateHasChanged));
        // Undo and redo from the toolbar or the keyboard replace the edited part; re-render everything.
        editorContext.History.Changed += StateHasChanged;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            shortcutReference = DotNetObjectReference.Create(this);
            await JS.InvokeVoidAsync("gwire.enableUndoRedoShortcuts", editorElement, shortcutReference);
        }
    }

    /// <summary>
    /// Ctrl+Z / Ctrl+Y.
    /// </summary>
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

    /// <summary>
    /// Delete or Backspace key, see <see cref="CascadingPartEditorContext.DeleteSelectedPoint"/>.
    /// </summary>
    [JSInvokable]
    public Task DeleteSelectedPoint() => editorContext.DeleteSelectedPoint();

    public async ValueTask DisposeAsync()
    {
        editorContext.History.Changed -= StateHasChanged;
        if (shortcutReference is not null)
        {
            await JS.InvokeVoidAsync("gwire.disableUndoRedoShortcuts", editorElement);
            shortcutReference.Dispose();
        }
    }
}
