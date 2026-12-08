using Gwire.Components.Dialogs.SearchDialog;
using Gwire.Models;
using Gwire.Models.Pairs;
using Gwire.Serialization;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using System.Text.Json;

namespace Gwire.Pages;

/// <summary>
/// The scheme editor toolbar: file and repository actions, PDF export, zoom, undo/redo, share link,
/// and the buttons that add parts and cables and toggle the details panel, measurement pair, and signal mode.
/// </summary>
public partial class SchemeEditorToolbar : IAsyncDisposable
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private GwirePartsService GwireParts { get; set; } = default!;

    [Inject]
    private ConfirmationService ConfirmationService { get; set; } = default!;

    [Inject]
    private MessageService MessageService { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private ILogger<SchemeEditorToolbar> Logger { get; set; } = default!;

    [Inject]
    private SchemePdfExporter PdfExporter { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter]
    public EventCallback ReloadRepository { get; set; }

    /// <summary>
    /// If present, this file will be searched in the repository and opened in the scheme editor after the repository has been loaded.
    /// </summary>
    [Parameter]
    public string? OpenJson { get; set; }

    private SchemeEditorState State => Context.State;

    private int ZoomPercentage => (int)MathF.Round(State.Zoom * 100);

    private bool HasUnsavedChanges => Context.History.HasEntries
        || State.Circuit.Name != State.UnchangedSchemeDetails.Name
        || State.Circuit.Description != State.UnchangedSchemeDetails.Description
        || !State.Circuit.Tags.SequenceEqual(State.UnchangedSchemeDetails.Tags);

    private readonly CancellationTokenSource disposeCancellation = new();

    private string? shareLink;

    /// <summary>
    /// Bootstrap modal shown while a PDF is exported or a scheme is loaded from the repository.
    /// </summary>
    private ElementReference progressModal;

    private bool isLoadingScheme;

    private SearchOptions<GwireSchemeInfo> schemeSearchOptions = default!;

    private bool SchemeSearchIsShown;

    protected override void OnInitialized()
    {
        GwireParts.Changed += HandleRepositoryChanged;
        schemeSearchOptions = GwireParts.CreateSchemeSearchOptions();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && OpenJson is not null)
        {
            await OpenJsonSchemeAsync(OpenJson);
        }
    }

    private void HandleRepositoryChanged() => StateHasChanged();

    private async Task<bool> ConfirmDiscardChangesAsync() => !HasUnsavedChanges ||
        await ConfirmationService.ShowAsync("Unsaved changes",
            "This scheme has unsaved changes. Do you want to discard them and continue?") == ConfirmationResult.YES;

    private Task ToggleDetails() => Context.ChangeState(state => state.ShowDetails = !state.ShowDetails);

    private Task ToggleSignalMode() => Context.History.IsFrozen
        ? Task.CompletedTask
        : Context.ChangeState(state => state.ShowSignalMode = !state.ShowSignalMode);

    private async Task SetZoomAsync(float zoom)
    {
        await JS.InvokeVoidAsync("gwire.setSchemeZoom", Context.EditorElement, zoom);
    }

    private Task SetZoomPercentageAsync(int percentage) => SetZoomAsync(percentage / 100f);

    private async Task NewScheme()
    {
        if (Context.History.IsFrozen || !await ConfirmDiscardChangesAsync() || Context.History.IsFrozen)
        {
            return;
        }

        await SetCircuit(new Circuit(), null);
    }

    private Task SetCircuit(Circuit circuit, string? repositorySchemeFile)
    {
        Context.History.Clear();
        return Context.ChangeState(state =>
        {
            state.Circuit = circuit;
            state.RepositorySchemeFile = repositorySchemeFile;
            state.UnchangedSchemeDetails = (circuit.Name, circuit.Description, circuit.Tags.ToArray());
            state.SourceGroundPairs.Clear();
            state.SourceGroundPairs.Add(new SourceGroundPair());
            state.ShowSourceGroundPair = false;
            state.ShowSignalMode = false;
            state.SelectedPart = null;
        });
    }

    private Task ImportSchemeAsync(InputFileChangeEventArgs eventArgs) =>
        ImportSchemeAsync(() => Task.FromResult(eventArgs.File.OpenReadStream()), null);

    private async Task ImportSchemeAsync(Func<Task<Stream>> openJsonStream, string? repositorySchemeFile)
    {
        if (Context.History.IsFrozen)
        {
            return;
        }

        Circuit circuit;
        Context.History.Freeze();
        try
        {
            await using var stream = await openJsonStream();
            circuit = await ObjectJsonSerializer.ImportAsync<Circuit>(stream);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or IOException or TaskCanceledException)
        {
            Logger.LogError(exception, "Scheme import failed.");
            MessageService.Show("Scheme import failed", "The scheme JSON could not be read or does not contain a valid scheme.", MessageType.Danger);
            return;
        }
        finally
        {
            Context.History.Unfreeze();
        }

        if (isLoadingScheme)
        {
            await JS.InvokeVoidAsync("gwire.hidePdfExportProgress", progressModal);
        }

        if (Context.History.IsFrozen || !await ConfirmDiscardChangesAsync() || Context.History.IsFrozen)
        {
            return;
        }

        await SetCircuit(circuit, repositorySchemeFile);
        await JS.InvokeVoidAsync("gwire.fitSchemeContent", Context.EditorElement);
        MessageService.Show("Scheme imported", "Scheme imported successfully.", MessageType.Success);
    }

    private async Task ExportPdfAsync()
    {
        if (Context.History.IsFrozen || State.Circuit.Parts.Count == 0)
        {
            return;
        }

        Context.History.Freeze();
        try
        {
            await JS.InvokeVoidAsync("gwire.showPdfExportProgress", progressModal);
            await PdfExporter.ExportAsync(Context.EditorElement, State.Circuit.Name);
        }
        catch (JSException exception)
        {
            Logger.LogError(exception, "Scheme PDF export failed.");
            MessageService.Show("PDF export failed", "The PDF could not be created. Please try again; see the browser console for details.", MessageType.Danger);
        }
        finally
        {
            try
            {
                await JS.InvokeVoidAsync("gwire.hidePdfExportProgress", progressModal);
            }
            finally
            {
                Context.History.Unfreeze();
            }
        }
    }

    private async Task ExportSchemeAsync()
    {
        if (Context.History.IsFrozen)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(State.Circuit.Name))
        {
            await JS.InvokeVoidAsync("alert", "Before exporting, add the scheme information and enter a scheme name.");
            await Context.ChangeState(state => state.ShowDetails = true);
            return;
        }

        try
        {
            await using var stream = new MemoryStream();
            await ObjectJsonSerializer.ExportAsync<Circuit>(State.Circuit, stream);
            stream.Position = 0;

            using var streamReference = new DotNetStreamReference(stream);
            await JS.InvokeVoidAsync("gwire.downloadFileFromStream", ObjectJsonSerializer.CreateFileName(State.Circuit.Name, "scheme"), streamReference);
        }
        catch (Exception exception) when (exception is JsonException or IOException or JSException)
        {
            Logger.LogError(exception, "Scheme export failed.");
            MessageService.Show("Scheme export failed", "The scheme could not be exported. Your scheme is still open; see the browser console for details.", MessageType.Danger);
        }
    }

    private async Task SearchSchemesAsync()
    {
        if (Context.History.IsFrozen || SchemeSearchIsShown)
        {
            return;
        }

        SchemeSearchIsShown = true;
        StateHasChanged();
        var scheme = await schemeSearchOptions.Result;
        if (scheme is null || Context.History.IsFrozen)
        {
            return;
        }

        await LoadRepositorySchemeAsync(scheme);
    }

    private void ShowShareLink() =>
        shareLink = $"{Navigation.BaseUri}?page=scheme-editor&open-json={Uri.EscapeDataString(State.RepositorySchemeFile!)}";

    private async Task OpenJsonSchemeAsync(string file)
    {
        try
        {
            await GwireParts.Loaded.WaitAsync(disposeCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        var scheme = GwireParts.Schemes.FirstOrDefault(info => info.File == file);
        if (scheme is null)
        {
            return;
        }

        await LoadRepositorySchemeAsync(scheme);
        StateHasChanged();
    }

    private async Task LoadRepositorySchemeAsync(GwireSchemeInfo scheme)
    {
        isLoadingScheme = true;
        try
        {
            await ImportSchemeAsync(async () =>
            {
                await JS.InvokeVoidAsync("gwire.showPdfExportProgress", progressModal);
                return await GwireParts.LoadSchemeAsync(scheme);
            }, scheme.File);
        }
        finally
        {
            try
            {
                await JS.InvokeVoidAsync("gwire.hidePdfExportProgress", progressModal);
            }
            finally
            {
                isLoadingScheme = false;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        disposeCancellation.Cancel();
        disposeCancellation.Dispose();
        GwireParts.Changed -= HandleRepositoryChanged;
        await JS.InvokeVoidAsync("gwire.hidePdfExportProgress", progressModal);
    }
}
