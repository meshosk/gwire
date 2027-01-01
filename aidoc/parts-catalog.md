# Parts catalog

Parts, tags, and example schemes come from the separate repository
[meshosk/gwire-parts-catalog](https://github.com/meshosk/gwire-parts-catalog). The client
reads it over raw GitHub URLs; nothing is written back.

Code: `Gwire/Services/RepoService/` (`GwirePartsService`, `GwireRepoIndex`,
`GwirePartInfo`, `GwireSchemeInfo`; namespace `Gwire.Services`).

## Loading

0. `InitializeAsync` first loads the parts and schemes saved locally (see [below](#saved-locally)), so they are
   available also without the repository.
1. `MainLayout` shows a `LoadingNotice` at startup and calls
   `GwirePartsService.InitializeAsync()`. The editors are not rendered until loading
   succeeds or the user chooses to continue without the repository in `RepositoryErrorDialog` (Retry or Continue).
2. `InitializeAsync` fetches
   `https://raw.githubusercontent.com/meshosk/gwire-parts-catalog/refs/heads/main/index.json`
   (`GwireRepoIndex`), then in parallel:
   - `tags`: a JSON array of tag strings,
   - `partsIndex` + `partsDir`: a list of part file names, each loaded as a `CircuitPart`
     and held in `Parts` as a `GwirePartInfo` (`Part`, `File`, `IsLocal = false`),
   - `schemesIndex` (+ `schemesDir` for later downloads): a list of `GwireSchemeInfo`
     (file, name, description, tags).
   Paths are resolved relative to `index.json`. Requests use browser `no-cache`.
   A missing (404) tags, parts index, part file, or schemes index is logged and skipped.
3. Local parts and schemes (`IsLocal` in `GwirePartInfo` and `GwireSchemeInfo`) follow the repository ones in the lists. `Changed` is raised
   at the end; pages subscribe to refresh.
4. The "Reload repository data" toolbar button calls the cascading `ReloadRepository`
   callback, which loads it again the same way.
5. `index.json` contains `updated`, the time when the catalog manager rebuilt the indexes (`RepositoryUpdated`). Every
   60 minutes after the first load `RepositoryUpdateWatcher`, started in `Program.cs`, calls `CheckRepositoryUpdateAsync`,
   which downloads only `index.json`; when its time is newer, `IsRepositoryUpdateAvailable` is set. `AppVersion` in the toolbars shows the date, the number of repository parts and
   schemes (without the local ones), and then a notice.

`LoadSchemeAsync(info)` downloads one scheme file as a stream, or reads a local one from IndexedDB; the scheme editor imports it
through the normal JSON import path.

## Using catalog data

- `Parts` feeds the "Add part" search dialog in the scheme editor and "Get part from repo"
  in the part editor. Always `Clone()` a catalog part before putting it in a scheme or
  editing it.
- `Tags` is the only list of allowed tags: both editors let users pick existing tags only.

## Saved locally

The disk button in both editors, "Save part locally…" in the context menu of a part in a scheme, and the AI bridge save parts and schemes in the browser's IndexedDB:
`LocalLibraryService` and `wwwroot/js/indexed-db.js` (database `gwire`, stores `parts`, `schemes`, `editor`). Use
`GwirePartsService` to save, open, and delete them; it also updates `Parts` and `Schemes`.

- The content is the same JSON as an export. The key is the export file name (`ObjectJsonSerializer.CreateFileName`), so
  a local name is unique. A repository item can have the same name.
- `PartEditorState.Source` and `SchemeEditorState.Source` hold the info of the item the open part or scheme was opened from or
  saved to. With `IsLocal` it is saved locally; null means new or imported. The models themselves do not know their file.
- `LocalLibraryService.ConfirmSaveAsync` runs before saving. It asks before replacing another item with the same name; saving
  again under the same name does not ask. After a rename the name is checked again and the old item stays.
- "Save part locally…" (`SchemeEditor.SavePartLocallyAsync`) saves a copy of a scheme part, with its values and text, under the name entered in `SavePartDialog`. When
  the user does not want to replace a part with that name, the dialog opens again. The part in the scheme does not change.
- The browser can delete the data, so the first save in a browser shows a notice (once, `IsInBrowser`) and asks for persistent
  storage. The desktop app (`gwire:` protocol) shows none. The web and the desktop app have separate data.
- The `editor` store holds the last opened part and scheme (local or repository file) and whether the notice was shown.
- Local items are deleted with the trash button in the search dialog, after a confirmation, or by the AI (`delete_local_part`,
  `delete_local_scheme`). Both use `DeleteLocalPartAsync` / `DeleteLocalSchemeAsync`, which also set `Source` to null when the
  item is open, so it stays open as unsaved. Schemes keep their copies of a deleted part.

The desktop app also reads the catalog from GitHub, so it needs network access for it.
