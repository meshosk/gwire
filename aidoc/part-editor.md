# Part editor

Route `/part-editor`. Files in `Gwire/Pages/PartEdit/`, plus the toolbar in `Gwire/Pages/Toolbars/`:

| File | Role |
| --- | --- |
| `PartEditor.razor` / `.razor.cs` / `.razor.css` | Page: creates the context, lays out toolbar, sidebar tabs and canvas, Ctrl+Z/Y and Delete shortcuts. |
| `PartEditorToolbar` | Toolbar (in the layout's `editor-toolbar` section, with its own `CascadingValue` of the context): file and catalog actions, undo/redo, adding points and pairs. |
| `PartEditorCanvas` | Canvas: connection lines, points, the part's text and the pairs' value texts over `PartSvgBackground`; dragging points and texts. |
| `CascadingPartEditorContext` | The editor model, cascaded from the page to the toolbar, the sidebar and the canvas: `Model`, `ChangeModel`, `Select`, `History`, `SetEditedPart`, and the shared edit methods. |
| `PartPropertiesTab` | Part tab: name, description, value text, size, tags, SVG background. |
| `PartPointsTab` | Points tab: point list, selected point detail and Delete, then the two editors below. |
| `PartConnectionPairsEditor` | List, edit and delete coils, resistors, capacitors and outputs between two points. |
| `PartPotentiometersEditor` | List, edit and delete potentiometers (A/W/B points, resistance). |
| `PairValueFields` (`Components/`) | The value inputs of one pair (resistance, capacitance, inductance, input impedance, pot resistance) with their labels and units, used by both editors above and by the scheme's `PartValuesDialog`. Each input passes its change as an `Action` to `OnChange`; the part editor runs it with `ChangeModel`. |
| `PartStateGroupComponent`, `PartStateComponent`, `PartPointGroupComponent` | Edit state groups, their states, and the connection groups (shorted points) of a state. |

The edited part and all editor selections live in `EditorStateService.PartEditor`
(`PartEditorState`), so the work survives navigation to the scheme editor and back. Only the page
reads that service, to create the context; everything else reads the model through the context.
The canvas itself is `Components/PartSvgBackground` (grid, artwork, crop rectangle); `PartEditorCanvas` puts the
points, lines and value text into it as child content.

## Layout

The toolbar has two rows: file, history and help actions on top, and buttons that add a
connection point, a coil, resistor or capacitor pair, a potentiometer, or an output below. Inside one `ChangeModel`
the toolbar creates the pair with its points (`CreateCoil(part)` and so on) and passes it to `CircuitPart.AddPair`.

Two columns:

- **Sidebar** (`BootstrapTabs`) with three tabs:
  - **Part** (`PartPropertiesTab`): name, description, tags (only tags that exist in the catalog), width/height,
    SVG background import with position and rotation, optional custom value text.
  - **Points** (`PartPointsTab`): select a point and edit its label and X/Y, edit
    connection pairs and potentiometers.
  - **States** (`PartStateGroupComponent`, disabled until the part has points): state groups, states, and connection
    groups. The selected connection group tab is `PartEditorState.ActiveConnectionGroup`;
    while the States tab is open, clicking a point on the canvas toggles its membership.
    Selecting a state does not change the part's saved `ActiveState`.
- **Canvas**: SVG preview of the part with its artwork (`PartSvgBackground`), draggable
  points, and the draggable texts: the part's `CustomTextValue` and the value text of each pair with
  `ShowValue`. A text has no handle point; it is dragged by itself and its position is its center. Connection groups of the state being edited are drawn with colors from
  `ConnectionGroup.GetLineColor(index)`.
  A drag (point, text, crop rectangle move or resize) changes only a preview kept in the
  component; the model changes once, on pointer up, with one `ChangeModel`. Pointer cancel drops the
  preview. A point click without a drag (under 2 px) selects it and, in the States tab, toggles its
  membership. If undo or redo replaced the part, or Delete removed the point, during the drag, the drag
  is dropped on pointer up.

## File and catalog actions

- New part, open part from the catalog (`SearchDialog`), import/export `*.part.json`
  (`ObjectJsonSerializer`), import an SVG file as artwork.
- **Save locally** (disk button) needs a name, runs `ConfirmSaveAsync`, saves with `GwirePartsService.SavePartAsync`, and clears
  the history (see [parts-catalog.md](parts-catalog.md#saved-locally)). A repository part becomes a local copy with a new `Id`.
- Save and export run `ValidatePotentiometers()` first.
- Replacing the edited part asks for confirmation when the history has entries.

## Changing the model

`CascadingPartEditorContext` is the only way to change the edited part or the selection:

- Read the edited part and the selection from `Model` (`PartEditorState`). It is writable, but by
  rule (not enforced by types) nothing outside `ChangeModel` or `Select` may change it.
- `ChangeModel(editor => …)` runs the change as one undoable edit.
- `Select(editor => …)` changes only the selection (point, state group, state, connection group, tab);
  it is not recorded in the history.
- After each change the context runs its `changed` callback, created with the page as receiver, so the
  page, the canvas and every component that takes the context re-render.
- `History` (read-only property, the part editor history): the toolbar and the shortcuts use it directly
  for undo, redo, `CanUndo`/`CanRedo`, `HasEntries` and `Clear` after saving. The page subscribes to
  `History.Changed` and re-renders, so an undo or redo refreshes everything.
- `SetEditedPart` (new, opened or imported part, with the `GwirePartInfo` it was opened from; clears the history and remembers the part as last opened).

There is no history freezing in the part editor and no `Disabled` state for its controls.
How a change becomes a history entry: [undo-redo.md](undo-redo.md#part-editor-snapshots).

Where edit logic lives: write it where the change is made (the component or page that
makes it). As soon as the same logic is needed in two places, move it into one method of
`CascadingPartEditorContext` and call that method from both. Current shared methods:
`DeleteSelectedPoint` (Delete key, Delete button), `TogglePointInGroup` (canvas click, "Selected point
to group" button), `SelectState` (States tab, `SetEditedPart`), `SetPairValueShown` ("Show value" in the pairs
and potentiometers editors; a shown text starts between the pair's points).
