using Gwire.Components.Dialogs.SearchDialog;
using Gwire.Models;
using Gwire.Serialization;
using Gwire.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using System.Text.Json;

namespace Gwire.Pages.Toolbars;

/// <summary>
/// The scheme editor toolbar: file and repository actions, PDF export, zoom, undo/redo, share link,
/// and the buttons that add parts and cables and toggle the details panel, measurement pair, and signal mode.
/// </summary>
public partial class SchemeEditorToolbar : IAsyncDisposable
{
    #region cascade&inject&params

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

    #endregion

    private SchemeEditorState State => Context.State;

    private int ZoomPercentage => (int)MathF.Round(State.Zoom * 100);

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
        Context.History.FrozenChanged += StateHasChanged;
        schemeSearchOptions = GwireParts.CreateSchemeSearchOptions();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        if (OpenJson is not null)
        {
            await OpenJsonSchemeAsync(OpenJson);
        }
        else if (!State.LastOpenedRestored)
        {
            await RestoreLastOpenedSchemeAsync();
        }
    }

    private void HandleRepositoryChanged() => StateHasChanged();

    private async Task<bool> ConfirmDiscardChangesAsync() => !Context.HasUnsavedChanges ||
        await ConfirmationService.ShowAsync("Unsaved changes",
            "This scheme has unsaved changes. Do you want to discard them and continue?") == ConfirmationResult.YES;

    private Task ToggleDetails() => Context.ChangeState(state => state.ShowDetails = !state.ShowDetails);

    private Task ToggleSignalMode() => Context.History.IsFrozen
        ? Task.CompletedTask
        : Context.ChangeState(state => state.ShowSignalMode = !state.ShowSignalMode);

    /// <summary>
    /// Adds a cable in the middle of the visible part of the canvas.
    /// </summary>
    private async Task AddCableAsync() =>
        Context.AddCableNear(await JS.InvokeAsync<Point>("gwire.getSchemeCenter", Context.EditorElement));

    /// <summary>
    /// Lets the user choose a part and adds it in the middle of the visible part of the canvas.
    /// </summary>
    private async Task AddPartAsync() =>
        await Context.SearchPartsNearAsync(await JS.InvokeAsync<Point>("gwire.getSchemeCenter", Context.EditorElement));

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

        await Context.SetCircuit(new Circuit(), null);
    }

    /// <summary>
    /// The disk button: saves the scheme locally after the name and the confirmations of
    /// <see cref="LocalLibraryService.ConfirmSaveAsync"/> are checked.
    /// </summary>
    private async Task SaveSchemeAsync()
    {
        if (Context.History.IsFrozen)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(State.Circuit.Name))
        {
            MessageService.Show("Scheme not saved", "Enter a scheme name before saving.", MessageType.Warning);
            await Context.ChangeState(state => state.ShowDetails = true);
            return;
        }

        try
        {
            if (!await GwireParts.LocalLibrary.ConfirmSaveAsync(LocalLibraryService.Schemes,
                ObjectJsonSerializer.CreateFileName(State.Circuit.Name, "scheme"), State.Source is { IsLocal: true } source ? source.File : null) || Context.History.IsFrozen)
            {
                return;
            }

            await Context.SaveLocallyAsync();
            MessageService.Show("Scheme saved", "Scheme saved locally.", MessageType.Success);
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            Logger.LogError(exception, "Saving the scheme locally failed.");
            MessageService.Show("Scheme not saved", "The scheme could not be saved. The storage may be full or not available; export the scheme as JSON instead.", MessageType.Danger);
        }
    }

    private Task ImportSchemeAsync(InputFileChangeEventArgs eventArgs) =>
        ImportSchemeAsync(() => Task.FromResult(eventArgs.File.OpenReadStream()), null);

    /// <param name="openJsonStream">Opens the scheme JSON.</param>
    /// <param name="scheme">The repository or local scheme the JSON belongs to, or null for a file of the user.</param>
    private async Task ImportSchemeAsync(Func<Task<Stream>> openJsonStream, GwireSchemeInfo? scheme)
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

        await Context.SetCircuit(circuit, scheme);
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

        await LoadSchemeAsync(scheme);
    }

    private void ShowShareLink() =>
        shareLink = $"{Navigation.BaseUri}?page=scheme-editor&open-json={Uri.EscapeDataString(State.Source!.File)}";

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

        var scheme = GwireParts.Schemes.FirstOrDefault(info => !info.IsLocal && info.File == file);
        if (scheme is null)
        {
            return;
        }

        await LoadSchemeAsync(scheme);
        StateHasChanged();
        if (State.Source is { IsLocal: false } source && source.File == file)
        {
            // Without open-json in the address, a reload opens the last opened scheme instead of this one again.
            Navigation.NavigateTo("?page=scheme-editor", replace: true);
        }
    }

    /// <summary>
    /// Opens the scheme that was open before the app was reloaded, unless the AI already changed the empty one.
    /// </summary>
    private async Task RestoreLastOpenedSchemeAsync()
    {
        State.LastOpenedRestored = true;
        if (!Context.HasUnsavedChanges && await GwireParts.FindLastOpenedSchemeAsync() is { } scheme)
        {
            await LoadSchemeAsync(scheme);
            StateHasChanged();
        }
    }

    private async Task LoadSchemeAsync(GwireSchemeInfo scheme)
    {
        isLoadingScheme = true;
        try
        {
            await ImportSchemeAsync(async () =>
            {
                await JS.InvokeVoidAsync("gwire.showPdfExportProgress", progressModal);
                return await GwireParts.LoadSchemeAsync(scheme);
            }, scheme);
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
        Context.History.FrozenChanged -= StateHasChanged;
        await JS.InvokeVoidAsync("gwire.hidePdfExportProgress", progressModal);
    }
}
