# Architecture

Gwire is a single-page Blazor WebAssembly app. All logic runs in the browser. The only
network traffic is reading the parts catalog (and chosen schemes) from GitHub raw files, and,
when the user turns on the AI bridge, a WebSocket to the local Gwire MCP server
([mcp-bridge.md](mcp-bridge.md)).

## Startup

`Gwire/Program.cs` registers the root components and these **scoped** services (in
WebAssembly, scoped means one instance for the whole app session):

| Service | Responsibility |
| --- | --- |
| `HttpClient` | Base address = app base URL. Used by the catalog service, and by `MainLayout` for the release notes. |
| `LocalLibraryService` | Stores parts and schemes saved locally, what was opened last, and the app version whose release notes were seen in IndexedDB; asks the confirmations before saving. See [parts-catalog.md](parts-catalog.md#saved-locally). |
| `GwirePartsService` | Downloads and holds catalog parts, tags, and scheme list, together with the parts and schemes the user saved locally. See [parts-catalog.md](parts-catalog.md). |
| `RepositoryUpdateWatcher` | Checks every 60 minutes whether the repository has newer data; started in `Program.cs`. See [parts-catalog.md](parts-catalog.md#loading). |
| `MessageService` | Raises toast messages (`Show(title, text, MessageType)`), displayed by `MessageToasts`. |
| `DialogService` | `await OpenAsync<TDialog, TResult>(dialog => …)` opens a dialog and returns `DialogResult<TResult>`; rendered by `DialogHost`. See [ui-conventions.md](ui-conventions.md#dialogs-messages-and-search). |
| `ConfirmationService` | `await ShowAsync(title, text)` returns `DialogResult<ConfirmationResult>`, `ShowNoticeAsync` has only an OK button; opens `ConfirmationDialog` through `DialogService`. One confirmation at a time (semaphore). |
| `UndoRedoService` | Independent undo/redo histories keyed by `HistoryIds`. See [undo-redo.md](undo-redo.md). |
| `EditorStateService` | Holds `SchemeEditorState` and `PartEditorState` so both editors keep their document, selection, zoom, etc. when the user navigates between pages. |
| `SchemePdfExporter` | Calls `gwire.exportSchemePdf` in JavaScript. |
| `AiBridgeService` | Connects to the local Gwire MCP server while the robot button in the editor toolbar is on and passes each request to the matching command class (`CommonCommands`, `PartCommands`, `SchemeCommands`), which it creates itself. See [mcp-bridge.md](mcp-bridge.md). |

When adding a service, register it in `Program.cs` the same way and inject it with
`[Inject]` in the component's code-behind.

## Routing and layout

- `App.razor` uses `MainLayout` as the default layout and `Pages/NotFound` for unknown routes.
- `/` (`Pages/Home.razor`) immediately redirects to `?page=scheme-editor`.
- `MainLayout` renders:
  - a header with navigation buttons for the two editors and a
    `<SectionOutlet SectionName="editor-toolbar" />`. Each editor page fills it with
    `<SectionContent SectionName="editor-toolbar">`, so page-specific toolbar buttons
    live in the page's own `.razor` file.
  - the page body, only after the repository was loaded or the user chose to continue without it
    (`canUseApp`). The body gets a cascading `EventCallback` named `ReloadRepository`
    that pages use for the "Reload repository data" button.
  - at startup, before the page body, `WelcomeDialog` (`ShowWelcomeAsync`): a welcome with a link to the wiki and the text of
    the GitHub release `vX.Y.Z` of the running version, once per version (also for a fix release). If the release cannot be
    loaded within 5 seconds, the very first start shows only the welcome; after a change of the version nothing is shown
    and the next start tries again. It must stay before the body, because `DialogHost` closes all dialogs on navigation.
  - `MessageToasts`, `DialogHost` and the `LoadingNotice` of the repository, once, globally.
- Other named section: `svg-context-menu` (filled by `SvgContextMenu`, rendered inside
  the scheme SVG).

## State that survives navigation

Pages are recreated on navigation, so a page must not keep document state in its own
fields. Instead it reads and writes through `EditorStateService.SchemeEditor` or
`EditorStateService.PartEditor`, which the editors cascade to their components through
`CascadingSchemeEditorContext.State` and `CascadingPartEditorContext.Model`. Use them directly
(`State.Zoom`), without wrapper properties.
Only transient UI flags (loading notice) stay in page fields.

After a page reload only what was open last is remembered: on its first render each editor toolbar opens the
last opened repository or local item again (`LastOpenedRestored` in the state). Unsaved changes are lost.

## Change notification

Models are plain classes. `BaseCircuitPart` exposes `event Action? Changed` and
`NotifyChanged()`. Renderers subscribe to their part's `Changed` event (and unsubscribe
when the parameter changes or on dispose) and call `StateHasChanged()`. Model methods
that move or connect things (`CircuitPart.MoveTo`, `ConnectionPoint.Connect/Disconnect`,
`CircuitPart.UpdateConnectedCablePoints`) raise the events for you. If you mutate a
model property directly and the canvas does not refresh, call `NotifyChanged()` on the
owning part.

Services raise their own events (`GwirePartsService.Changed`,
`UndoRedoHistoryWrapper.Changed`); pages subscribe in `OnInitialized` and unsubscribe in
`DisposeAsync`.

## JavaScript interop

Browser-only features (pointer capture, pan/zoom, keyboard shortcuts, context menu
positioning, file download, PDF export, Bootstrap modals) are in `wwwroot/js`. See
[js-interop.md](js-interop.md).

## Offline and hosting

`wwwroot/service-worker.published.js` caches published assets. `index.html` skips service
worker registration on `localhost` and on the desktop `gwire:` protocol. The base path
`/` is rewritten to `/gwire/` by the GitHub Pages workflow; do not hard-code absolute
paths, use relative URLs.
