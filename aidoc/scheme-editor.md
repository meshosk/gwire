# Scheme editor

Route `/scheme-editor`. Files in `Gwire/Pages/`, plus the toolbar in `Gwire/Pages/Toolbars/` and the renderers in `Gwire/Components/Renderers/`:

| File | Role |
| --- | --- |
| `SchemeEditor.razor` / `.razor.cs` / `.razor.css` | Page: creates the context, lays out toolbar, details panel, canvas and canvas context menu; runs the edits made in `PartTextDialog`, `PartValuesDialog`, `PartRotationDialog` and `SavePartDialog`; keyboard shortcuts; zoom and viewport callbacks from `scheme-pan.js`; delete, duplicate, selection. |
| `SchemeEditorToolbar` | Toolbar (in the layout's `editor-toolbar` section, with its own `CascadingValue` of the context): new, save locally, open from the repository or the local ones (also `?open-json=` on start, passed by the page as `OpenJson`), import/export JSON, PDF export, the loading notices, reload, zoom, undo/redo, share link, toggles. |
| `SchemeDetailsPanel` | Details panel: name, description, tags. |
| `CascadingSchemeEditorContext` | Cascaded from the page to everything above: `State`, `History`, `EditorElement`, `ExecuteAction`, `ChangeState`, and the shared `AddCable`, `AddCableNear`, `ToggleSourceGroundPair`, `SearchPartsAsync`, `SearchPartsNearAsync`. |

## What the page does

- Toolbar (rendered into the layout's `editor-toolbar` section): new scheme, save locally, open scheme
  from the catalog or saved locally, import/export JSON, export PDF, reload catalog, pan mode toggle,
  undo/redo, zoom controls, details panel (name, description, tags), add cable, add part,
  measurement pair toggle, signal mode toggle, cable numbers toggle (`ShowCableNumbers`: each cable shows its
  index in `Circuit.Parts`, the number the MCP tools use, in a label outlined in the cable color at the middle of
  its longest straight piece, `CablePart.GetLabelPosition`; drawn by `CableNumbersRenderer` after everything else
  on the canvas, so on top of the signal ribbons, and outside the PDF content), help and sponsor links.
- Canvas: one `<svg class="scheme-editor-canvas">` with a grid background. Parts and cables
  are drawn inside `<g data-pdf-content>`; only that group is exported to PDF.
- Right-click on the background opens `SvgContextMenu` (add part, add cable, measurement pair).
- The selected item is drawn last (`OrderBy(ReferenceEquals(part, SelectedPart))`) so it
  is on top.
- Before replacing the current scheme (new, import, open from catalog) the page calls
  `ConfirmDiscardChangesAsync()`, which asks only when `CascadingSchemeEditorContext.HasUnsavedChanges`
  (history entries or changed details). The scheme is then replaced with
  `CascadingSchemeEditorContext.SetCircuit`, which the AI bridge's `new_scheme` uses too. It sets the default coil
  colors, except in a scheme saved locally.
- The disk button needs a scheme name, runs `ConfirmSaveAsync`, and saves with `CascadingSchemeEditorContext.SaveLocallyAsync`,
  which clears the history and sets `SchemeEditorState.Source` to the local scheme (see [parts-catalog.md](parts-catalog.md#saved-locally)).
- After a scheme from `?open-json=` is opened, the parameter is removed from the address, so a reload opens the last opened scheme.

The document and view settings live in `EditorStateService.SchemeEditor`
(`SchemeEditorState`), not in page fields. See [architecture.md](architecture.md#state-that-survives-navigation).

## Renderers

| Component | Draws / handles |
| --- | --- |
| `CircuitPartRenderer` | One `CircuitPart`: SVG artwork (`SvgBackground`), custom text and the value texts of pairs with `ShowValue`, connection point circles, selection outline, drag to move, and its context menu (pot positions, coil signal color, state selection per state group, edit text, edit values, rotate, save part locally, duplicate, delete). |
| `CablePartRenderer` | One `CablePart`: path, endpoint handles, dragging endpoints and snapping them to the nearest part point, adding bend points, color. Uses `CableBendPoints` for bend handles. Where a cable crosses over a cable drawn before it (later in `Circuit.Parts`, selected last), a short white outline (`cable-crossing-outline`, 5 px each side) is drawn under it at the crossing (`SignalPathGeometry.GetCrossings`); cables meeting at a point get none. The PDF export removes it. |
| `CableBendPoints` | Drag, remove, and round/sharp toggle for cable bend points. |
| `TextLines` | The lines of a part's `CustomTextValue` as `tspan`s, centered on its position; used here and in `PartEditorCanvas`. |
| `PartRotationHandle` | The rotation handle of the selected part, above the cables and outside the PDF content; hidden in cable mode. Dragging the ball rotates the part (`CircuitPart.RotateTo`) in whole degrees and snaps within 3° of 0, 90, 180, and 270. The exact angle is set in `PartRotationDialog`. Texts of a rotated part stay horizontal. |
| `CableDrawingRenderer` | Cable mode: draws the unfinished cable, highlights the point the next click connects to, and adds and drags bend points. See [Cable mode](#cable-mode). |
| `CircuitTerminalRenderer` | Subclass of `CircuitPartRenderer` for the power source and ground terminals of a `SourceGroundPair`; dragging attaches them to points. |
| `CircuitPathRenderer` | Highlights every connection reachable from the power source terminal. |
| `CircuitSignalRenderer` | Signal mode: ribbons in each coil's solid color, a ring in the coil color around both pins of every shown coil (`signal-coil-ring`) and, on top of them, one point signal popup (`PointSignalModal`) for each point in `State.OpenSignalPopups`. Clicking a point (`ConnectionPointRenderer`) toggles its popup through `ChangeState`: popups are independent, each closes on its own, at most one is open per spot (a point and the points connected to it), and a popup follows its point when it moves. The list is cleared when signal mode turns off (also on a new or loaded scheme). Geometry in `SignalPathGeometry`. |

The page cascades a `CascadingSchemeEditorContext` (`Gwire/Pages/CascadingSchemeEditorContext.cs`)
to the toolbar, the details panel, and the canvas. It exposes:

- `State` (the `SchemeEditorState`: circuit, source/ground pairs, zoom, view toggles, …) and the read-only `History`.
- `ExecuteAction(action)`: one undoable change. The page re-renders through `History.Changed`.
- `ChangeState(state => …)`: a change not recorded in the history (view toggles, details panel, scheme name,
  loading a new scheme). It runs the `changed` callback created with the page as receiver, so the page and
  every component that takes the context re-render. A click re-renders only its own component, so changes made
  outside the page must use it.
- `EditorElement`: the page's root element (`@ref="editorContext.EditorElement"`) for JS interop in other
  components (toolbar zoom, PDF export).
- `AddCable` and `SearchPartsAsync` put a cable or the chosen part exactly at the clicked position (canvas context menu).
  `AddCableNear` and `SearchPartsNearAsync` (toolbar) put it in the middle of the visible canvas (`gwire.getSchemeCenter`) or, when
  another cable or part is there, at the nearest free place in circles around it.
- `ToggleSourceGroundPair`: used from two places (toolbar and canvas context menu).

Renderers read the circuit, the pairs and the zoom from `Context.State` instead of parameters,
and use `Context.History` instead of injecting `UndoRedoService`. Logic used in one place stays where the
change is made; logic needed in two places becomes one context method (same rule as the part editor).

Renderers receive the model object as an `[EditorRequired]` parameter, subscribe to its
`Changed` event in `SetParametersAsync` (see the pattern in
[ui-conventions.md](ui-conventions.md#component-patterns)), and report selection back
through a two-way bound `IsSelected` / `IsSelectedChanged` parameter.

## Pointer interaction pattern

Dragging follows the same sequence in every renderer:

1. `pointerdown` (primary button only): store the pointer id, start positions, and call
   `Context.History.Freeze()`. `gwire.enablePointerCapture` (in `pointer-capture.js`) keeps
   pointer events on the element.
2. `pointermove`: convert the client delta to scheme units by dividing by `Context.State.Zoom`, and
   move the model (`CircuitPart.MoveTo`, cable point `LocalPosition`, …).
3. `pointerup`: if something changed, push an undo action with `Context.History.addRedoAction`
   (the change is already applied, so not `ExecuteAction`). Always `Context.History.Unfreeze()`.
4. `pointercancel` or dispose during a drag: undo the in-progress change and unfreeze.

A movement under 2 px counts as a click (selection) rather than a drag.

## Cable mode

Toggled with the toolbar button or the C key (`SchemeEditorState.CableModeEnabled`) and on until it is turned off. The first
click starts a cable, the second one finishes it; each end connects to the nearest part point
(`CascadingSchemeEditorContext.FindNearestPartPoint`, 20 units, also used when dragging a cable end) or stays free.

- Pressing on a cable while no cable is being drawn adds a bend point there and drags it until the release, as one
  `ChangeCableRouteAction`; on an existing bend point it drags that one. The release selects the cable, so the bend point is
  visible even after a click without a drag; selecting it on the press would re-render the page and delay the drag, so until then
  `CableDrawingRenderer` draws the dragged bend point. A part point within 20 units has priority: the press starts a cable there. The cable is hit
  within 9 screen pixels at any zoom. The toolbar toggle or the B key (`SchemeEditorState.RoundedBendsEnabled`) sets whether
  new bend points are sharp or rounded, also those added from the cable's context menu. While the pointer is over a cable, a circle
  in the cable color shows where pressing would add a bend point; the preview and the press use the same `FindBend`.
  Outside cable mode the circle shows where "Add bend point" in the cable's context menu would add it (`HoverCable`),
  and it stays there while that menu is open (`PositionContent` of `SvgContextMenu`). Both draw it with `CableBendPreview`. Esc or a right click during the drag restores the cable.
- `cable-drawing.js` takes the pointer before the renderers, so parts, cables, and cable ends cannot be dragged in this mode, only bend points.
  It ignores the pointer in pan mode, which has priority, and inside `foreignObject` (menus, signal popups).
- The unfinished cable is `CascadingSchemeEditorContext.DrawnCable`, not a part of the circuit. The history is frozen while it
  exists, but wheel zoom stays allowed. Finishing it is one `AddPartAction` with both ends already connected.
- Right click, Esc, turning the mode off, or leaving the canvas (except by touch) cancels it. Without an unfinished cable, right click
  opens the context menu as usual and Esc turns the mode off. The point tooltip has
  `pe-none`, because moving the pointer onto it would leave the canvas.

## Zoom and pan

`wwwroot/js/scheme-pan.js` owns the viewport transform, wheel zoom, Space-to-pan and the
pan toggle button (`#scheme-pan-toggle`). It calls back into the page through
`[JSInvokable]` methods `HandleZoomChanged`, `HandleViewportChanged`; the page stores the
values in `SchemeEditorState` so they survive navigation. Zoom is clamped to 0.2–2.
Wheel zoom changes only the SVG `viewBox` while the wheel turns and calls `HandleZoomChanged` once,
after 150 ms without wheel events (or right away on `pointerdown`, before a drag starts), so the scheme is
not re-rendered on every wheel step. The wheel does not zoom while a mouse button is pressed; if .NET
rejects the zoom (history frozen), the viewport goes back. Toolbar zoom is reported at once.
After a scheme is loaded (import or repository) the toolbar calls `gwire.fitSchemeContent`, which zooms and
centers the view on the parts and cables (`[data-pdf-content]`) with 20 px padding, within the 0.2–2 zoom limits.
Set zoom from C# with `gwire.setSchemeZoom`, not by assigning the field.

## Keyboard

`wwwroot/js/undo-redo.js`: Ctrl/Cmd+Z undo, Ctrl/Cmd+Shift+Z or Ctrl/Cmd+Y redo
(`HandleHistoryShortcut`), Delete/Backspace deletes the selected item
(`DeleteSelectedPart`). Shortcuts are ignored while typing in inputs.

## Adding a new scheme action

1. Add a toolbar button with `disabled="@Context.History.IsFrozen"` or a menu item with
   `Disabled="@Context.History.IsFrozen"` (`editorContext.History` on the page).
2. Create an `IUndoableAction` in `Gwire/UndoRedo/Actions/` and run it with
   `ExecuteAction(action)` on the cascading context. It returns `false` and does nothing while
   the history is frozen, otherwise it applies the action and records it. See [undo-redo.md](undo-redo.md).
   An edit made in a dialog freezes the history while the dialog is open (`OpenDialogFrozenAsync` on the page) and runs
   `ExecuteAction` after it closes.
