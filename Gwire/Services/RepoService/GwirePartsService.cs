using Gwire.Components.Dialogs.SearchDialog;
using Gwire.Models;
using Gwire.Serialization;
using Microsoft.AspNetCore.Components.WebAssembly.Http;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gwire.Services;

/// <summary>
/// Service provides parts for scheme editor or for editing them in part editor
/// </summary>
/// <param name="httpClient"></param>
/// <param name="localLibrary">Stores the parts and schemes saved locally.</param>
/// <param name="messageService">Shows that local parts or schemes could not be loaded or deleted.</param>
/// <param name="confirmation">Asks before the user deletes a local part or scheme.</param>
/// <param name="editorState">An open part or scheme that is deleted stays open as unsaved.</param>
public sealed partial class GwirePartsService(HttpClient httpClient, LocalLibraryService localLibrary, MessageService messageService,
    ConfirmationService confirmation, EditorStateService editorState)
{
    /// <summary>
    /// Where to search for repo index. 
    /// </summary>
    private const string IndexUrl = "https://raw.githubusercontent.com/meshosk/gwire-parts-catalog/refs/heads/main/index.json";
    private static readonly JsonSerializerOptions PartJsonOptions = new(JsonSerializerDefaults.Web)
    {
        ReferenceHandler = ReferenceHandler.Preserve
    };

    /// <summary>
    /// List of tags that can be used to filter parts in the scheme editor.
    /// </summary>
    public List<string> Tags { get; } = [];
    /// <summary>
    /// List of parts that can be used in the scheme editor. It contains user created parts and parts from the Gwire parts catalog repository. 
    /// </summary>
    public List<GwirePartInfo> Parts { get; } = [];

    /// <summary>
    /// Search metadata and file names from the repository's schemes index and of the schemes saved locally.
    /// </summary>
    public List<GwireSchemeInfo> Schemes { get; } = [];

    /// <summary>
    /// The storage of the parts and schemes saved locally.
    /// </summary>
    public LocalLibraryService LocalLibrary => localLibrary;

    /// <summary>
    /// When the indexes of the loaded repository data were rebuilt; null when it is not loaded or does not contain the time.
    /// </summary>
    public DateTimeOffset? RepositoryUpdated { get; private set; }

    /// <summary>
    /// Whether the repository has newer data than the loaded one. Set by <see cref="CheckRepositoryUpdateAsync"/>.
    /// </summary>
    public bool IsRepositoryUpdateAvailable { get; private set; }

    public event Action? Changed;

    /// <summary>
    /// Completes after the repository data has been downloaded for the first time.
    /// </summary>
    public Task Loaded => loaded.Task;

    private readonly TaskCompletionSource loaded = new();

    private Uri? schemesDirectoryUrl;

    /// <summary>
    /// Returns the JSON of a scheme from the repository or from the ones saved locally.
    /// </summary>
    /// <exception cref="IOException">The local scheme does not exist or cannot be read.</exception>
    public async Task<Stream> LoadSchemeAsync(GwireSchemeInfo scheme)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        if (scheme.IsLocal)
        {
            var item = await localLibrary.GetAsync(LocalLibraryService.Schemes, scheme.File)
                ?? throw new IOException($"The local scheme '{scheme.File}' does not exist.");
            return new MemoryStream(Encoding.UTF8.GetBytes(item.Content!));
        }

        if (schemesDirectoryUrl is null)
        {
            throw new InvalidDataException("The catalog does not specify a schemes directory.");
        }

        var schemeUrl = new Uri(schemesDirectoryUrl, scheme.File);
        return await httpClient.GetStreamAsync(schemeUrl);
    }

    /// <summary>
    /// Creates the options of a search dialog over <see cref="Parts"/>.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    public SearchOptions<GwirePartInfo> CreatePartSearchOptions(string title) => new(
        (info, tags, textTerms) => GetRelevance(info.Part.Name, info.Part.Description, info.Part.Tags, tags, textTerms),
        info => info.Part.Name)
    {
        Title = title,
        Items = Parts,
        AvailableTags = Tags,
        IsLocalFunc = info => info.IsLocal,
        DeleteFunc = info => ConfirmDeleteAsync(info.Part.Name, () => DeleteLocalPartAsync(info.File))
    };

    /// <summary>
    /// Creates the options of the "Open scheme" search dialog over <see cref="Schemes"/>.
    /// </summary>
    public SearchOptions<GwireSchemeInfo> CreateSchemeSearchOptions() => new(
        (scheme, tags, textTerms) => GetRelevance(scheme.Name, scheme.Description, scheme.Tags, tags, textTerms),
        scheme => string.IsNullOrWhiteSpace(scheme.Name) ? scheme.File : scheme.Name)
    {
        Title = "Open scheme",
        Items = Schemes,
        AvailableTags = Tags,
        IsLocalFunc = scheme => scheme.IsLocal,
        DeleteFunc = scheme => ConfirmDeleteAsync(scheme.Name, () => DeleteLocalSchemeAsync(scheme.File))
    };

    /// <summary>
    /// Asks the user and deletes a local item. A failure is shown as a message.
    /// </summary>
    /// <returns>Whether the item was deleted.</returns>
    private async Task<bool> ConfirmDeleteAsync(string name, Func<Task> deleteAsync)
    {
        if ((await confirmation.ShowAsync("Delete saved item", $"Delete '{name}'? This cannot be undone.")).Value != ConfirmationResult.YES)
        {
            return false;
        }

        try
        {
            await deleteAsync();
            return true;
        }
        catch (IOException exception)
        {
            Trace.WriteLine(exception);
            messageService.Show("Not deleted", $"'{name}' could not be deleted. The storage may not be available.", MessageType.Danger);
            return false;
        }
    }

    /// <summary>
    /// One point for each searched tag the item has, plus one for each text term found in its name or
    /// description. Case-insensitive.
    /// </summary>
    private static int GetRelevance(string name, string description, IEnumerable<string> itemTags,
        IEnumerable<string> tags, IEnumerable<string> textTerms)
    {
        name = name.ToLowerInvariant();
        description = description.ToLowerInvariant();
        var lowerItemTags = itemTags.Select(tag => tag.ToLowerInvariant()).ToHashSet();

        return tags.Count(tag => lowerItemTags.Contains(tag.ToLowerInvariant()))
            + textTerms.Select(term => term.ToLowerInvariant())
                .Count(term => name.Contains(term) || description.Contains(term));
    }

    /// <summary>
    /// Saves the part locally under the file name created from its name, replacing a local part with that file name.
    /// Check the name first (<see cref="LocalLibraryService.ConfirmSaveAsync"/>).
    /// </summary>
    /// <returns>The saved part in <see cref="Parts"/>.</returns>
    /// <exception cref="IOException">The storage is not available or full.</exception>
    public async Task<GwirePartInfo> SavePartAsync(CircuitPart part)
    {
        ArgumentNullException.ThrowIfNull(part);

        var saved = new GwirePartInfo
        {
            Part = part.Clone(), // saving as clone, because clone has disconnected points
            File = ObjectJsonSerializer.CreateFileName(part.Name, "part"),
            IsLocal = true
        };
        await localLibrary.PutAsync(LocalLibraryService.Parts,
            await CreateLocalItemAsync(saved.Part, saved.File, part.Name, part.Description, part.Tags));

        var index = Parts.FindIndex(existing => existing.IsLocal && existing.File == saved.File);
        if (index >= 0)
        {
            Parts[index] = saved;
        }
        else
        {
            Parts.Add(saved);
        }
        Changed?.Invoke();
        return saved;
    }

    /// <summary>
    /// Saves the scheme locally, like <see cref="SavePartAsync"/>.
    /// </summary>
    /// <returns>The saved scheme in <see cref="Schemes"/>.</returns>
    /// <exception cref="IOException">The storage is not available or full.</exception>
    /// <exception cref="JsonException">A connection references a point outside the scheme.</exception>
    public async Task<GwireSchemeInfo> SaveSchemeAsync(Circuit circuit)
    {
        ArgumentNullException.ThrowIfNull(circuit);

        var item = await CreateLocalItemAsync(circuit, ObjectJsonSerializer.CreateFileName(circuit.Name, "scheme"),
            circuit.Name, circuit.Description, circuit.Tags);
        await localLibrary.PutAsync(LocalLibraryService.Schemes, item);

        var saved = CreateLocalSchemeInfo(item);
        Schemes.RemoveAll(scheme => scheme.IsLocal && scheme.File == saved.File);
        Schemes.Add(saved);
        Changed?.Invoke();
        return saved;
    }

    /// <summary>
    /// Deletes a part saved locally. When it is open in the part editor, it stays there unsaved.
    /// </summary>
    /// <exception cref="IOException">The storage is not available.</exception>
    public async Task DeleteLocalPartAsync(string file)
    {
        await localLibrary.DeleteAsync(LocalLibraryService.Parts, file);
        Parts.RemoveAll(part => part.IsLocal && part.File == file);
        if (editorState.PartEditor.Source is { IsLocal: true } source && source.File == file)
        {
            editorState.PartEditor.Source = null;
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Deletes a scheme saved locally. When it is open in the scheme editor, it stays there unsaved.
    /// </summary>
    /// <exception cref="IOException">The storage is not available.</exception>
    public async Task DeleteLocalSchemeAsync(string file)
    {
        await localLibrary.DeleteAsync(LocalLibraryService.Schemes, file);
        Schemes.RemoveAll(scheme => scheme.IsLocal && scheme.File == file);
        if (editorState.SchemeEditor.Source is { IsLocal: true } source && source.File == file)
        {
            editorState.SchemeEditor.Source = null;
        }
        Changed?.Invoke();
    }

    public Task SetLastOpenedPartAsync(GwirePartInfo? part) =>
        localLibrary.SetLastOpenedAsync("part", part?.File, part is { IsLocal: true });

    public Task SetLastOpenedSchemeAsync(GwireSchemeInfo? scheme) =>
        localLibrary.SetLastOpenedAsync("scheme", scheme?.File, scheme is { IsLocal: true });

    /// <summary>
    /// Returns the part opened last before a reload, or null when there is none or it is not loaded.
    /// </summary>
    public async Task<GwirePartInfo?> FindLastOpenedPartAsync() =>
        await localLibrary.GetLastOpenedAsync("part") is { } last
            ? Parts.FirstOrDefault(part => part.IsLocal == last.IsLocal && part.File == last.File)
            : null;

    /// <summary>
    /// Returns the scheme opened last before a reload, or null when there is none or it is not in <see cref="Schemes"/>.
    /// </summary>
    public async Task<GwireSchemeInfo?> FindLastOpenedSchemeAsync() =>
        await localLibrary.GetLastOpenedAsync("scheme") is { } last
            ? Schemes.FirstOrDefault(scheme => scheme.IsLocal == last.IsLocal && scheme.File == last.File)
            : null;

    private static async Task<LocalItem> CreateLocalItemAsync<T>(T value, string file, string name, string description, List<string> tags)
    {
        await using var stream = new MemoryStream();
        await ObjectJsonSerializer.ExportAsync(value, stream);
        return new LocalItem
        {
            File = file,
            Name = name,
            Description = description,
            Tags = [.. tags],
            Content = Encoding.UTF8.GetString(stream.ToArray())
        };
    }

    private static GwireSchemeInfo CreateLocalSchemeInfo(LocalItem item) => new()
    {
        File = item.File,
        Name = item.Name,
        Description = item.Description,
        Tags = item.Tags,
        IsLocal = true
    };

    /// <summary>
    /// Loads the parts and schemes saved locally. What cannot be read is skipped with a message.
    /// </summary>
    private async Task LoadLocalAsync()
    {
        LocalItem[] partItems;
        LocalItem[] schemeItems;
        try
        {
            partItems = await localLibrary.GetAllAsync(LocalLibraryService.Parts);
            schemeItems = await localLibrary.GetAllInfosAsync(LocalLibraryService.Schemes);
        }
        catch (IOException exception)
        {
            Trace.WriteLine(exception);
            messageService.Show("Local data not loaded", "Your locally saved parts and schemes could not be loaded.", MessageType.Danger);
            return;
        }

        var parts = new List<GwirePartInfo>();
        foreach (var item in partItems)
        {
            try
            {
                await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(item.Content!));
                parts.Add(new GwirePartInfo
                {
                    Part = await ObjectJsonSerializer.ImportAsync<CircuitPart>(stream),
                    File = item.File,
                    IsLocal = true
                });
            }
            catch (InvalidDataException exception)
            {
                Trace.WriteLine(exception);
                messageService.Show("Local part not loaded", $"The local part '{item.Name}' could not be read.", MessageType.Danger);
            }
        }

        Parts.RemoveAll(part => part.IsLocal);
        Parts.AddRange(parts);
        Schemes.RemoveAll(scheme => scheme.IsLocal);
        Schemes.AddRange(schemeItems.Select(CreateLocalSchemeInfo));
    }

    /// <summary>
    /// Loads the parts and schemes saved locally, then the repository data; the local ones stay available when the
    /// repository cannot be loaded.
    /// </summary>
    public async Task InitializeAsync()
    {
        await LoadLocalAsync();

        var index = await GetRepositoryJsonAsync<GwireRepoIndex>(IndexUrl)
            ?? throw new InvalidDataException("The Gwire parts catalog index is empty.");

        var tagsTask = LoadTagsAsync(index.Tags);
        var schemesTask = LoadSchemesAsync(index.SchemesIndex);
        var partsTask = LoadPartsAsync(index.PartsDirectory, index.PartsIndex);
        await Task.WhenAll(tagsTask, schemesTask, partsTask);
        var parts = await partsTask;
        var tags = await tagsTask;
        var schemes = await schemesTask;

        schemesDirectoryUrl = string.IsNullOrWhiteSpace(index.SchemesDirectory)
            ? null
            : new Uri(new Uri(IndexUrl), index.SchemesDirectory);

        Tags.Clear();
    
        Tags.AddRange(tags.Where(t => t is not null));
        var ownParts = Parts.Where(part => part.IsLocal).ToArray();
        Parts.Clear();
        Parts.AddRange(parts.Where(p => p is not null));
        Parts.AddRange(ownParts);
        var localSchemes = Schemes.Where(scheme => scheme.IsLocal).ToArray();
        Schemes.Clear();
        Schemes.AddRange(schemes.Where(s => s is not null));
        Schemes.AddRange(localSchemes);
        RepositoryUpdated = index.Updated;
        IsRepositoryUpdateAvailable = false;
        loaded.TrySetResult();
        Changed?.Invoke();
    }

    /// <summary>
    /// Downloads only the repository index and sets <see cref="IsRepositoryUpdateAvailable"/>.
    /// </summary>
    public async Task CheckRepositoryUpdateAsync()
    {
        var index = await GetRepositoryJsonAsync<GwireRepoIndex>(IndexUrl);
        IsRepositoryUpdateAvailable = index?.Updated > (RepositoryUpdated ?? DateTimeOffset.MinValue);
        Changed?.Invoke();
    }

    private async Task<T?> GetRepositoryJsonAsync<T>(string url, JsonSerializerOptions? options = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.SetBrowserRequestCache(BrowserRequestCache.NoCache);
        using var response = await httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(options);
    }

    private async Task<List<GwireSchemeInfo>> LoadSchemesAsync(string schemesIndexFile)
    {
        if (string.IsNullOrWhiteSpace(schemesIndexFile))
        {
            return [];
        }

        var schemesIndexUrl = new Uri(new Uri(IndexUrl), schemesIndexFile).AbsoluteUri;
        try
        {
            return await GetRepositoryJsonAsync<List<GwireSchemeInfo>>(schemesIndexUrl) ?? [];
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            Trace.WriteLine($"The Gwire parts catalog schemes index file '{schemesIndexFile}' was not found. No schemes will be available.");
            return [];
        }
    }

    private async Task<List<string>> LoadTagsAsync(string tagsFile)
    {
        if (string.IsNullOrWhiteSpace(tagsFile))
        {
            return [];
        }

        var tagsUrl = new Uri(new Uri(IndexUrl), tagsFile).AbsoluteUri;
        try {
            return await GetRepositoryJsonAsync<List<string>>(tagsUrl) ?? [];
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            Trace.WriteLine($"The Gwire parts catalog tags file '{tagsFile}' was not found. No tags will be available.");
            return [];
        }

    }

    private async Task<List<GwirePartInfo>> LoadPartsAsync(string partsDirectory, string partsIndexFile)
    {
        if (string.IsNullOrWhiteSpace(partsDirectory) || string.IsNullOrWhiteSpace(partsIndexFile))
        {
            return [];
        }

        var partsIndexUrl = new Uri(new Uri(IndexUrl), partsIndexFile).AbsoluteUri;
        var partsDirectoryUrl = new Uri(new Uri(IndexUrl), partsDirectory);
        var partFiles = new List<string>();
        try
        {
            var loadedPartFiles = await GetRepositoryJsonAsync<List<string>>(partsIndexUrl);
            partFiles = loadedPartFiles ?? [];
            if (loadedPartFiles is null)
            {
                Trace.WriteLine($"The Gwire parts catalog parts index file '{partsIndexFile}' is empty. No parts will be available.");
            }
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            Trace.WriteLine($"The Gwire parts catalog parts index file '{partsIndexFile}' was not found. No parts will be available.");
        }

        var parts = await Task.WhenAll(partFiles.Select(async partFile =>
        {
            var partUrl = new Uri(partsDirectoryUrl, partFile).AbsoluteUri;
            try {
                var part = await GetRepositoryJsonAsync<CircuitPart>(partUrl, PartJsonOptions);
                if (part is null)
                {
                    Trace.WriteLine($"The Gwire parts catalog part '{partFile}' is empty. It will be skipped.");
                    return null;
                }

                return new GwirePartInfo { Part = part, File = partFile };
            } catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                Trace.WriteLine($"The Gwire parts catalog part '{partFile}' was not found. It will be skipped.");
            }
            return null;
        }));

        return [.. parts.OfType<GwirePartInfo>()];
    }
}
