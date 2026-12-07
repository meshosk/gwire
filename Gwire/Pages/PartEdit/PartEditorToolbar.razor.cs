using Gwire.Components.Dialogs.SearchDialog;
using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Serialization;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// The part editor toolbar: file and catalog actions, undo/redo, and buttons that add points and pairs.
/// </summary>
public partial class PartEditorToolbar : IDisposable
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private MessageService MessageService { get; set; } = default!;

    [Inject]
    private ConfirmationService ConfirmationService { get; set; } = default!;

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    [Parameter]
    public EventCallback ReloadRepository { get; set; }

    /// <summary>
    /// Raised after "New part" replaced the edited part.
    /// </summary>
    [Parameter]
    public EventCallback NewPartCreated { get; set; }

    private PartEditorState Model => Context.Model;

    private IEnumerable<CircuitPart> AvailableParts => GwireParts.Parts;

    private bool PartSearchIsShown;

    private SearchOptions<CircuitPart> partSearchOptions = default!;

    protected override void OnInitialized()
    {
        GwireParts.Changed += HandleRepositoryChanged;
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
            await Context.SetEditedPart(partToSave);
        }
        else
        {
            Context.History.Clear();
        }
        MessageService.Show("Part saved", savedAsCopy ? "Part saved as your own copy." : "Part saved to the parts service.", MessageType.Success);
    }

    private async Task NewPart()
    {
        if (!await ConfirmDiscardChangesAsync())
        {
            return;
        }

        await Context.SetEditedPart(new CircuitPart());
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
        var part = await partSearchOptions.Result;
        if (part is null || !await ConfirmDiscardChangesAsync())
        {
            return;
        }

        await Context.SetEditedPart(part.Clone());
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

            await Context.SetEditedPart(part);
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

    public void Dispose() => GwireParts.Changed -= HandleRepositoryChanged;
}
