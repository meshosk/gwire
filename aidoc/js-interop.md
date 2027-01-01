# JavaScript interop

Global scripts in `wwwroot/js/` are loaded by `<script>` tags in `wwwroot/index.html` and expose
functions on `window.gwire`; inside, the logic is organized in classes (for example
`UndoRedoShortcuts`, `SchemePan`, `SvgContextMenu`).

| File | Functions | Used for |
| --- | --- | --- |
| `pointer-capture.js` | `enablePointerCapture` | Pointer capture while dragging. |
| `scheme-pan.js` | `enableSchemePan`, `disableSchemePan`, `setSchemeZoom`, `fitSchemeContent`, `getSchemeCenter` | Viewport, its center, wheel zoom, fit to scheme, pan mode, Space key. |
| `undo-redo.js` | `enableUndoRedoShortcuts`, `disableUndoRedoShortcuts` | Ctrl/Cmd+Z/Y; Delete calls `DeleteSelectedPart` (scheme) or `DeleteSelectedPoint` (part editor). |
| `cable-drawing.js` | `attachCableDrawing` | Cable mode: passes the pointer in scheme coordinates (with capture while a bend point is dragged), Esc, and the C and B keys to `CableDrawingRenderer`; outside cable mode only the pointer over a cable, for the bend point preview. |
| `point-tooltip.js` | `enablePointTooltip`, `disablePointTooltip` | Label of the connection point under the pointer in the scheme editor: one delegated Bootstrap tooltip that reads `data-point-label`, set by `ConnectionPointRenderer`. |
| `svg-context-menu.js` | `attachSvgContextMenu`, `showSvgContextMenu`, `showSvgContextSubmenu` | Context menu opening and placement. |
| `svg-background.js` | `fitSvgBackground` | Fitting part artwork. |
| `file-download.js` | `downloadFileFromStream` | Saving exports (`DotNetStreamReference`). |
| `scheme-pdf-export.js` | `exportSchemePdf` | PDF export with jsPDF. |
| `loading-notice.js` | `showLoadingNotice`, `hideLoadingNotice` | Bootstrap modal of the `LoadingNotice` component. |
| `indexed-db.js` | ES module exports | IndexedDB storage of local parts and schemes, imported by `LocalLibraryService`. |
| `confirmation-modal.js`, `part-text-modal.js` | ES module exports | Imported as modules by `DialogBase`, not global. `part-text-modal.js` focuses the text input (`PartTextDialog`, `PartRotationDialog`, `SavePartDialog`). |

Collocated module: `SearchDialog.razor.js`.

## Rules

- New global functions go under `window.gwire` (`window.gwire = window.gwire || {};`) with a
  `<script>` tag in `index.html` before the Blazor script. Code used by one component is an ES
  module imported with `JS.InvokeAsync<IJSObjectReference>("import", "./…/Name.razor.js")`.
- JS calls .NET through `DotNetObjectReference.Create(this)` and public `[JSInvokable]` methods;
  dispose the reference in `DisposeAsync`.
- Use JS only for what .NET cannot do (DOM measurement, pointer capture, downloads, PDF). Model logic stays in C#.
