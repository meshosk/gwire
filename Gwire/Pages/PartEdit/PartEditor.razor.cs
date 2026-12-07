using Gwire.Components.Dialogs.SearchDialog;
using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Serialization;
using Gwire.Services;
using Gwire.UndoRedo;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Gwire.Pages.PartEdit;

public partial class PartEditor : ComponentBase, IAsyncDisposable
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private MessageService MessageService { get; set; } = default!;

    [Inject]
    private ConfirmationService ConfirmationService { get; set; } = default!;

    [Inject]
    private EditorStateService EditorStateService { get; set; } = default!;

    [Inject]
    private UndoRedoService UndoRedoService { get; set; } = default!;

    [CascadingParameter(Name = "ReloadRepository")]
    public EventCallback ReloadRepository { get; set; }

    /// <summary>
    /// The edited part and the selection; change them only through <see cref="editorContext"/>.
    /// </summary>
    private PartEditorState Model => editorContext.Model;

    private bool HasUnsavedChanges => editorContext.History.HasEntries;

    private IEnumerable<CircuitPart> AvailableParts => GwireParts.Parts;

    /// <summary>
    /// Drawn position of the value text: the drag preview while it is dragged, otherwise the model position.
    /// </summary>
    private Point ValuePosition => valueDragPointerId is null ? Model.EditedPart.ValuePosition : dragPosition;

    private bool PartSearchIsShown;

    /// <summary>
    /// Index of the States sidebar tab; only there do canvas clicks toggle connection group membership.
    /// </summary>
    private const int StatesTabIndex = 2;

    private object partTabsKey = new();

    private SearchOptions<CircuitPart> partSearchOptions = default!;

    /// <summary>
    /// Cascaded to the sidebar tabs and the canvas. Its changes re-render this page and every component that takes it.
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

    private ConnectionPoint? draggedPoint;

    private long? valueDragPointerId;

    private Point dragOffset;

    /// <summary>
    /// Preview position of the dragged point or value text. The model changes only when the drag ends.
    /// </summary>
    private Point dragPosition;

    private bool pointWasDragged;

    protected override void OnInitialized()
    {
        GwireParts.Changed += HandleRepositoryChanged;
        editorContext = new CascadingPartEditorContext(EditorStateService.PartEditor,
            UndoRedoService.getHistory(HistoryIds.PartEditor),
            EventCallback.Factory.Create(this, StateHasChanged));
        partSearchOptions = new SearchOptions<CircuitPart>(
            (part, tags, textTerms) =>
            {
                var name = part.Name.ToLowerInvariant();
                var description = part.Description.ToLowerInvariant();
                var partTags = part.Tags.Select(tag => tag.ToLowerInvariant()).ToHashSet();

                return tags.Count(tag => partTags.Contains(tag.ToLowerInvariant()))
                    + textTerms.Select(term => term.ToLowerInvariant())
                        .Count(term => name.Contains(term) || description.Contains(term));
            },
            part => part.Name)
        {
            Title = "Open part",
            Items = GwireParts.Parts,
            AvailableTags = GwireParts.Tags
        };
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            shortcutReference = DotNetObjectReference.Create(this);
            await JS.InvokeVoidAsync("gwire.enableUndoRedoShortcuts", editorElement, shortcutReference);
        }
    }

    private void HandleRepositoryChanged() => StateHasChanged();

    private async Task<bool> ConfirmDiscardChangesAsync() => !HasUnsavedChanges ||
        await ConfirmationService.ShowAsync("Unsaved changes",
            "This part has unsaved changes. Do you want to discard them and continue?") == ConfirmationResult.YES;

    /// <summary>
    /// Undo or redo from the toolbar or Ctrl+Z/Y. An unfinished drag is dropped, because undo and redo replace the edited part.
    /// </summary>
    [JSInvokable]
    public void HandleHistoryShortcut(bool redo)
    {
        ResetPointDrag();
        if (redo)
        {
            editorContext.History.Redo();
        }
        else
        {
            editorContext.History.Undo();
        }
        StateHasChanged();
    }

    /// <summary>
    /// Delete or Backspace key, see <see cref="CascadingPartEditorContext.DeleteSelectedPoint"/>.
    /// </summary>
    [JSInvokable]
    public Task DeleteSelectedPoint()
    {
        ResetPointDrag();
        return editorContext.DeleteSelectedPoint();
    }

    private Task StartPointDrag(ConnectionPoint point, PointerEventArgs eventArgs)
    {
        if (draggedPoint is not null || valueDragPointerId is not null)
        {
            return Task.CompletedTask;
        }

        draggedPoint = point;
        var pointer = new Point(eventArgs);
        dragOffset = new Point(pointer.X - point.LocalPosition.X, pointer.Y - point.LocalPosition.Y);
        dragPosition = point.LocalPosition;
        pointWasDragged = false;
        return editorContext.Select(editor => editor.SelectedPointInEditor = point);
    }

    private void StartValueDrag(PointerEventArgs eventArgs)
    {
        if (draggedPoint is not null || valueDragPointerId is not null || eventArgs.Button != 0 || !eventArgs.IsPrimary)
        {
            return;
        }

        valueDragPointerId = eventArgs.PointerId;
        var pointer = new Point(eventArgs);
        dragOffset = new Point(pointer.X - Model.EditedPart.ValuePosition.X, pointer.Y - Model.EditedPart.ValuePosition.Y);
        dragPosition = Model.EditedPart.ValuePosition;
    }

    /// <summary>
    /// Moves only the drag preview; the model is changed in <see cref="EndPointDrag"/>.
    /// </summary>
    private void MoveDraggedItem(PointerEventArgs eventArgs)
    {
        if (valueDragPointerId is not null)
        {
            if (valueDragPointerId == eventArgs.PointerId)
            {
                var pointer = new Point(eventArgs);
                dragPosition = new Point(pointer.X - dragOffset.X, pointer.Y - dragOffset.Y);
            }
            return;
        }

        if (draggedPoint is not null)
        {
            var pointer = new Point(eventArgs);
            var nextPosition = new Point(pointer.X - dragOffset.X, pointer.Y - dragOffset.Y);
            pointWasDragged |= MathF.Abs(nextPosition.X - draggedPoint.LocalPosition.X) > 2 ||
                MathF.Abs(nextPosition.Y - draggedPoint.LocalPosition.Y) > 2;
            dragPosition = nextPosition;
        }
    }

    /// <summary>
    /// Ends a drag with one undoable change: the new position of the value text or the point. A point click
    /// without dragging toggles the point's membership in the active connection group while the States tab is open.
    /// </summary>
    private async Task EndPointDrag(PointerEventArgs eventArgs)
    {
        if (valueDragPointerId is not null)
        {
            if (valueDragPointerId == eventArgs.PointerId)
            {
                MoveDraggedItem(eventArgs);
                var valuePosition = dragPosition;
                ResetPointDrag();
                await editorContext.ChangeModel(editor => editor.EditedPart.ValuePosition = valuePosition);
            }
            return;
        }

        if (draggedPoint is not { } point)
        {
            return;
        }

        var wasDragged = pointWasDragged;
        var position = dragPosition;
        ResetPointDrag();
        if (wasDragged)
        {
            await editorContext.ChangeModel(editor => point.LocalPosition = position);
        }
        else if (Model.ActiveTabIndex == StatesTabIndex && Model.ActiveConnectionGroup is { } group)
        {
            await editorContext.TogglePointInGroup(group, point);
        }
    }

    /// <summary>
    /// Drops the drag preview; the model was not changed during the drag.
    /// </summary>
    private void CancelPointDrag(PointerEventArgs eventArgs)
    {
        if (valueDragPointerId is null || valueDragPointerId == eventArgs.PointerId)
        {
            ResetPointDrag();
        }
    }

    private void ResetPointDrag()
    {
        draggedPoint = null;
        valueDragPointerId = null;
        dragOffset = new Point();
        dragPosition = new Point();
        pointWasDragged = false;
    }

    /// <summary>
    /// Drawn position of a point: the drag preview for the dragged point, otherwise its model position.
    /// </summary>
    private Point PositionOf(ConnectionPoint point) =>
        pointWasDragged && ReferenceEquals(point, draggedPoint) ? dragPosition : point.LocalPosition;

    private Task AddPoint() => editorContext.ChangeModel(editor =>
    {
        var part = editor.EditedPart;
        var point = CreatePoint(part, $"Point {part.Points.Count + 1}", NextPointPosition(part));
        part.AddPoint(point);
        editor.SelectedPointInEditor = point;
    });

    /// <summary>
    /// Default position for the next new point, laid out in rows of five.
    /// </summary>
    private static Point NextPointPosition(CircuitPart part)
    {
        var count = part.Points.Count;
        return new Point(120 + (count % 5) * 140, 120 + (count / 5) * 100);
    }

    private static ConnectionPoint CreatePoint(CircuitPart part, string label, Point position) =>
        new(part) { Label = label, LocalPosition = position };

    private static CoilPair CreateCoil(CircuitPart part)
    {
        var position = NextPointPosition(part);
        return new CoilPair
        {
            Point1 = CreatePoint(part, "Signal", position),
            Point2 = CreatePoint(part, "Ground", new Point(position.X + 100, position.Y)),
            Color = ConnectionGroup.GetLineColor(part.ConnectionPairs.OfType<CoilPair>().Count())
        };
    }

    private static ResistorPair CreateResistor(CircuitPart part)
    {
        var position = NextPointPosition(part);
        return new ResistorPair
        {
            Point1 = CreatePoint(part, "Terminal 1", position),
            Point2 = CreatePoint(part, "Terminal 2", new Point(position.X + 100, position.Y))
        };
    }

    private static CapacitorPair CreateCapacitor(CircuitPart part)
    {
        var position = NextPointPosition(part);
        return new CapacitorPair
        {
            Point1 = CreatePoint(part, "Terminal 1", position),
            Point2 = CreatePoint(part, "Terminal 2", new Point(position.X + 100, position.Y))
        };
    }

    private static Potentiometer CreatePotentiometer(CircuitPart part)
    {
        var position = NextPointPosition(part);
        return new Potentiometer
        {
            A = CreatePoint(part, "A", position),
            W = CreatePoint(part, "W", new Point(position.X + 100, position.Y)),
            B = CreatePoint(part, "B", new Point(position.X + 200, position.Y))
        };
    }

    /// <summary>
    /// Creates the pair for the edited part, names it by its type, adds it in one undoable edit, and selects its first point.
    /// </summary>
    private Task AddPair(Func<CircuitPart, ConnectionPair> createPair) => editorContext.ChangeModel(editor =>
    {
        var part = editor.EditedPart;
        var pair = createPair(part);
        pair.Name = $"{pair.TypeName} {part.ConnectionPairs.Count(existing => existing.GetType() == pair.GetType()) + 1}";
        part.AddPair(pair);
        editor.SelectedPointInEditor = pair.GetPoints()[0];
    });

    private string PointClass(ConnectionPoint point) =>
        ReferenceEquals(point, Model.SelectedPointInEditor) ? "connection-point is-selected" : "connection-point";

    private bool ValidatePotentiometers()
    {
        if (!Model.EditedPart.HasValidPotentiometers())
        {
            MessageService.Show("Invalid potentiometer", "Each potentiometer needs a name and a positive total resistance.", MessageType.Danger);
            return false;
        }
        return true;
    }

    private async Task SavePartToService()
    {
        if (!ValidatePotentiometers())
        {
            return;
        }
        var savedAsCopy = Model.EditedPart.IsFromRepo || AvailableParts.Any(existing => existing.IsFromRepo && existing.Id == Model.EditedPart.Id);
        var partToSave = Model.EditedPart;
        if (savedAsCopy)
        {
            partToSave = Model.EditedPart.Clone();
            partToSave.Id = Guid.NewGuid();
            partToSave.IsFromRepo = false;
        }

        GwireParts.SavePart(partToSave);
        if (savedAsCopy)
        {
            await editorContext.SetEditedPart(partToSave);
        }
        else
        {
            editorContext.History.Clear();
        }
        MessageService.Show("Part saved", savedAsCopy ? "Part saved as your own copy." : "Part saved to the parts service.", MessageType.Success);
    }

    private async Task NewPart()
    {
        if (!await ConfirmDiscardChangesAsync())
        {
            return;
        }

        await editorContext.SetEditedPart(new CircuitPart());
        partTabsKey = new();
        await editorContext.Select(editor => editor.ActiveTabIndex = 0);
    }

    private async Task LoadSelectedPart()
    {
        if (PartSearchIsShown)
        {
            return;
        }

        PartSearchIsShown = true;
        StateHasChanged();
        var part = await partSearchOptions.Result;
        if (part is null || !await ConfirmDiscardChangesAsync())
        {
            return;
        }

        await editorContext.SetEditedPart(part.Clone());
        MessageService.Show("Part loaded", "Part loaded for editing.", MessageType.Success);
    }

    private async Task ImportPartAsync(InputFileChangeEventArgs eventArgs)
    {
        try
        {
            var part = await ObjectJsonSerializer.ImportAsync<CircuitPart>(eventArgs.File);
            if (!await ConfirmDiscardChangesAsync())
            {
                return;
            }

            await editorContext.SetEditedPart(part);
            MessageService.Show("Part imported", "Part imported successfully.", MessageType.Success);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            MessageService.Show("Part import failed", exception.Message, MessageType.Danger);
        }
    }

    private async Task ExportPartAsync()
    {
        if (!ValidatePotentiometers())
        {
            return;
        }
        await using var stream = new MemoryStream();
        await ObjectJsonSerializer.ExportAsync<CircuitPart>(Model.EditedPart, stream);
        stream.Position = 0;

        using var streamReference = new DotNetStreamReference(stream);
        await JS.InvokeVoidAsync("gwire.downloadFileFromStream", CreateFileName(Model.EditedPart.Name), streamReference);
    }

    /// <summary>
    /// Returns a safe file name for the part, replacing invalid characters with underscores and appending ".part.json" extension. If the name is empty or whitespace, it defaults to "part.json".
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    private static string CreateFileName(string name)
    {
        var safeName = string.Concat(name.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)).Trim();
        return string.IsNullOrWhiteSpace(safeName) ? "part.json" : $"{safeName}.part.json";
    }

    public async ValueTask DisposeAsync()
    {
        GwireParts.Changed -= HandleRepositoryChanged;
        if (shortcutReference is not null)
        {
            await JS.InvokeVoidAsync("gwire.disableUndoRedoShortcuts", editorElement);
            shortcutReference.Dispose();
        }
    }
}
