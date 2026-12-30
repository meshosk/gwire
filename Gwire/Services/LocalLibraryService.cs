using Gwire.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Services;

/// <summary>
/// Stores the parts and schemes the user saved locally, and what was opened last, in IndexedDB (<c>indexed-db.js</c>).
/// Failures of the storage (not available, full) are thrown as <see cref="IOException"/>.
/// <see cref="GwirePartsService"/> keeps the loaded lists; use it to save, open, and delete.
/// </summary>
public class LocalLibraryService(IJSRuntime js, NavigationManager navigation, ConfirmationService confirmation,
    ILogger<LocalLibraryService> logger)
{
    /// <summary>
    /// Whether the app runs in a browser, which can delete the data; the desktop app uses the gwire: protocol.
    /// </summary>
    public bool IsInBrowser => new Uri(navigation.BaseUri).Scheme != "gwire";

    public const string Parts = "parts";
    public const string Schemes = "schemes";

    private const string Editor = "editor";
    private const string BrowserWarning = "browserWarning";
    private const string SeenVersionKey = "seenVersion";

    private IJSObjectReference? module;

    /// <summary>
    /// Returns all items of a store with their content.
    /// </summary>
    public Task<LocalItem[]> GetAllAsync(string store) => InvokeAsync<LocalItem[]>("getAll", store);

    /// <summary>
    /// Returns all items of a store without their content.
    /// </summary>
    public Task<LocalItem[]> GetAllInfosAsync(string store) => InvokeAsync<LocalItem[]>("getAllInfos", store);

    public Task<LocalItem?> GetAsync(string store, string file) => InvokeAsync<LocalItem?>("get", store, file);

    public Task<bool> ExistsAsync(string store, string file) => InvokeAsync<bool>("exists", store, file);

    /// <summary>
    /// Saves the item; an item with the same file name is replaced.
    /// </summary>
    public Task PutAsync(string store, LocalItem item) => InvokeAsync<object?>("put", store, item);

    public Task DeleteAsync(string store, string file) => InvokeAsync<object?>("remove", store, file);

    /// <summary>
    /// Runs before saving: shows a notice, once per browser, that the browser can delete the data, and asks before
    /// replacing another item with the same file name.
    /// </summary>
    /// <param name="store">The store the item is saved in.</param>
    /// <param name="file">The file name the item will get.</param>
    /// <param name="savedFile">The file name the open item is already saved under, or null.</param>
    /// <returns>Whether to save.</returns>
    public async Task<bool> ConfirmSaveAsync(string store, string file, string? savedFile)
    {
        if (IsInBrowser && !await ExistsAsync(Editor, BrowserWarning))
        {
            await confirmation.ShowNoticeAsync("Saved only in this browser",
                "GWire will save this in your browser's storage. The browser can delete it, for example when you clear "
                + "browsing data, run low on disk space, or do not use GWire for a while. To keep your work safe, "
                + "export it to a JSON file or use the desktop app.");
            await InvokeAsync<object?>("put", Editor, new { key = BrowserWarning });
            await InvokeAsync<object?>("requestPersistence");
        }

        return file == savedFile || !await ExistsAsync(store, file)
            || (await confirmation.ShowAsync("Name already used",
                $"'{file}' is already saved locally. Do you want to replace it?")).Value == ConfirmationResult.YES;
    }

    /// <summary>
    /// Remembers what is open in an editor. Without a file (new or imported) nothing is opened after a reload.
    /// A failure is only logged, because the item itself is open.
    /// </summary>
    /// <param name="key">"part" or "scheme".</param>
    public async Task SetLastOpenedAsync(string key, string? file, bool isLocal)
    {
        try
        {
            if (file is not null)
            {
                await InvokeAsync<object?>("put", Editor, new LastOpenedItem { Key = key, File = file, IsLocal = isLocal });
            }
            else
            {
                await DeleteAsync(Editor, key);
            }
        }
        catch (IOException exception)
        {
            logger.LogError(exception, "The last opened {Key} could not be remembered.", key);
        }
    }

    /// <summary>
    /// Returns what was open in an editor, or null when it is not known.
    /// </summary>
    /// <param name="key">"part" or "scheme".</param>
    public async Task<LastOpenedItem?> GetLastOpenedAsync(string key)
    {
        try
        {
            return await InvokeAsync<LastOpenedItem?>("get", Editor, key);
        }
        catch (IOException exception)
        {
            logger.LogError(exception, "The last opened {Key} could not be read.", key);
            return null;
        }
    }

    /// <summary>
    /// Returns the app version whose welcome or release notes the user saw last, or null when they saw none.
    /// </summary>
    public async Task<string?> GetSeenVersionAsync() =>
        (await InvokeAsync<SeenVersion?>("get", Editor, SeenVersionKey))?.Version;

    public Task SetSeenVersionAsync(string version) =>
        InvokeAsync<object?>("put", Editor, new SeenVersion(SeenVersionKey, version));

    private async Task<T> InvokeAsync<T>(string function, params object?[] args)
    {
        try
        {
            module ??= await js.InvokeAsync<IJSObjectReference>("import", "./js/indexed-db.js");
            return await module.InvokeAsync<T>(function, args);
        }
        catch (JSException exception)
        {
            throw new IOException($"The local storage failed: {exception.Message}", exception);
        }
    }

    /// <summary>
    /// The record of the seen version, as it is stored in IndexedDB.
    /// </summary>
    private record SeenVersion(string Key, string Version);
}
