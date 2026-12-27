using Gwire.Components.Dialogs.SearchDialog;
using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Pages.PartEdit;
using Gwire.Serialization;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Gwire.Pages.Toolbars;

/// <summary>
/// The part editor toolbar: file and catalog actions, undo/redo, and buttons that add points and pairs.
/// </summary>
public partial class PartEditorToolbar : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private MessageService MessageService { get; set; } = default!;

    [Inject]
    private ConfirmationService ConfirmationService { get; set; } = default!;

    [Inject]
    private ILogger<PartEditorToolbar> Logger { get; set; } = default!;

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    [Parameter]
    public EventCallback ReloadRepository { get; set; }

    /// <summary>
    /// Raised after "New part" replaced the edited part.
    /// </summary>
    [Parameter]
    public EventCallback NewPartCreated { get; set; }

    #endregion

    private PartEditorState Model => Context.Model;

    private IEnumerable<GwirePartInfo> AvailableParts => GwireParts.Parts;

    private bool PartSearchIsShown;

    private SearchOptions<GwirePartInfo> partSearchOptions = default!;

    protected override void OnInitialized()
    {
        GwireParts.Changed += HandleRepositoryChanged;
        partSearchOptions = GwireParts.CreatePartSearchOptions("Open part");
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || Model.LastOpenedRestored)
        {
            return;
        }

        // Open the part that was open before the app was reloaded.
        Model.LastOpenedRestored = true;
        if (await GwireParts.FindLastOpenedPartAsync() is { } info && !Context.History.HasEntries)
        {
            await Context.SetEditedPart(info.Part.Clone(), info);
        }
    }

    private void HandleRepositoryChanged() => StateHasChanged();

    private async Task<bool> ConfirmDiscardChangesAsync() => !Context.History.HasEntries ||
        await ConfirmationService.ShowAsync("Unsaved changes",
            "This part has unsaved changes. Do you want to discard them and continue?") == ConfirmationResult.YES;

    private Task AddPoint() => Context.ChangeModel(editor =>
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

    private static OutputPair CreateOutput(CircuitPart part)
    {
        var position = NextPointPosition(part);
        return new OutputPair
        {
            Point1 = CreatePoint(part, "Signal", position),
            Point2 = CreatePoint(part, "Ground", new Point(position.X + 100, position.Y))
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

    private static BalancePotentiometer CreateBalancePotentiometer(CircuitPart part)
    {
        var position = NextPointPosition(part);
        return new BalancePotentiometer
        {
            A = CreatePoint(part, "A1", position),
            W = CreatePoint(part, "W1", new Point(position.X + 100, position.Y)),
            B = CreatePoint(part, "B1", new Point(position.X + 200, position.Y)),
            A2 = CreatePoint(part, "A2", new Point(position.X, position.Y + 100)),
            W2 = CreatePoint(part, "W2", new Point(position.X + 100, position.Y + 100)),
            B2 = CreatePoint(part, "B2", new Point(position.X + 200, position.Y + 100))
        };
    }

    /// <summary>
    /// Creates the pair for the edited part, names it by its type, adds it in one undoable edit, and selects its first point.
    /// </summary>
    private Task AddPair(Func<CircuitPart, ConnectionPair> createPair) => Context.ChangeModel(editor =>
    {
        var part = editor.EditedPart;
        var pair = createPair(part);
        pair.Name = $"{pair.TypeName} {part.ConnectionPairs.Count(existing => existing.GetType() == pair.GetType()) + 1}";
        part.AddPair(pair);
        editor.SelectedPointInEditor = pair.GetPoints()[0];
    });

    private bool ValidatePotentiometers()
    {
        if (!Model.EditedPart.HasValidPotentiometers())
        {
            MessageService.Show("Invalid potentiometer", "Each potentiometer needs a name and a positive total resistance.", MessageType.Danger);
            return false;
        }
        return true;
    }

    /// <summary>
    /// The disk button: saves the part locally after the name and the confirmations of
    /// <see cref="LocalLibraryService.ConfirmSaveAsync"/> are checked. A repository part becomes the user's own copy.
    /// </summary>
    private async Task SavePartToService()
    {
        if (!ValidatePotentiometers())
        {
            return;
        }

        var part = Model.EditedPart;
        if (string.IsNullOrWhiteSpace(part.Name))
        {
            MessageService.Show("Part not saved", "Enter a part name before saving.", MessageType.Warning);
            return;
        }

        var savedFile = Model.Source is { IsLocal: true } source ? source.File : null;
        try
        {
            if (!await GwireParts.LocalLibrary.ConfirmSaveAsync(LocalLibraryService.Parts,
                ObjectJsonSerializer.CreateFileName(part.Name, "part"), savedFile))
            {
                return;
            }

            var savedAsCopy = Model.Source is { IsLocal: false };
            Model.Source = await GwireParts.SavePartAsync(part);
            Context.History.Clear();
            await GwireParts.SetLastOpenedPartAsync(Model.Source);
            MessageService.Show("Part saved", savedAsCopy ? "Part saved locally as your own copy." : "Part saved locally.", MessageType.Success);
        }
        catch (IOException exception)
        {
            Logger.LogError(exception, "Saving the part locally failed.");
            MessageService.Show("Part not saved", "The part could not be saved. The storage may be full or not available; export the part as JSON instead.", MessageType.Danger);
        }
    }

    private async Task NewPart()
    {
        if (!await ConfirmDiscardChangesAsync())
        {
            return;
        }

        await Context.SetEditedPart(new CircuitPart(), null);
        await NewPartCreated.InvokeAsync();
        await Context.Select(editor => editor.ActiveTabIndex = 0);
    }

    private async Task LoadSelectedPart()
    {
        if (PartSearchIsShown)
        {
            return;
        }

        PartSearchIsShown = true;
        StateHasChanged();
        var info = await partSearchOptions.Result;
        if (info is null || !await ConfirmDiscardChangesAsync())
        {
            return;
        }

        await Context.SetEditedPart(info.Part.Clone(), info);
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

            await Context.SetEditedPart(part, null);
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
        await JS.InvokeVoidAsync("gwire.downloadFileFromStream", ObjectJsonSerializer.CreateFileName(Model.EditedPart.Name, "part"), streamReference);
    }

    public void Dispose() => GwireParts.Changed -= HandleRepositoryChanged;
}
