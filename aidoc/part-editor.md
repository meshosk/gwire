# Part editor

Route `/part-editor`. Files in `Gwire/Pages/PartEdit/`:

| File | Role |
| --- | --- |
| `PartEditor.razor` / `.razor.cs` / `.razor.css` | Page layout, toolbar, canvas, file actions, point and value-text dragging. |
| `PartEditor.History.cs` | Partial class with the snapshot-based undo logic (`BeginEdit`, `CompleteEdit`, `CancelEdit`, `ExecuteEdit`). |
| `CascadingPartEditorContext` | Cascaded once from the page to the sidebar: `State` (`PartEditorState`), `ExecuteEdit`, `Select`, `Disabled`. |
| `PartConnectionPairsEditor` | List, edit and delete coils, resistors, capacitors between two points. |
| `PartPotentiometersEditor` | List, edit and delete potentiometers (A/W/B points, resistance). |
| `PartStateGroupComponent`, `PartStateComponent`, `PartPointGroupComponent` | Edit state groups, their states, and the connection groups (shorted points) of a state. |

The edited part and all editor selections live in `EditorStateService.PartEditor`
(`PartEditorState`), so the work survives navigation to the scheme editor and back.

## Layout

The toolbar has two rows: file, history and help actions on top, and buttons that add a
connection point, a coil, resistor or capacitor pair, or a potentiometer below. The page creates
the pair with its points (`CreateCoil()` and so on) and passes it to `CircuitPart.AddPair`.

Two columns:

- **Sidebar** (`BootstrapTabs`) with three tabs:
  - **Part**: name, description, tags (only tags that exist in the catalog), width/height,
    SVG background import with position and rotation, optional custom value text.
  - **Points**: edit connection pairs and potentiometers, select a point
    and edit its label and X/Y.
  - **States** (disabled until the part has points): state groups, states, and connection
    groups. The selected connection group tab is `PartEditorState.ActiveConnectionGroup`;
    while the States tab is open, clicking a point on the canvas toggles its membership.
    Selecting a state does not change the part's saved `ActiveState`.
- **Canvas**: SVG preview of the part with its artwork (`PartSvgBackground`), draggable
  points, and the draggable value text. Connection groups of the state being edited are drawn with colors from
  `ConnectionGroup.GetLineColor(index)`.

## File and catalog actions

- New part, open part from the catalog (`SearchDialog`), import/export `*.part.json`
  (`ObjectJsonSerializer`), import an SVG file as artwork.
- **Save locally** calls `GwirePartsService.SavePart`, which stores a clone in memory
  for this session only (there is no persistent storage). A part that came from the
  catalog (`IsFromRepo`) is saved as a copy with a new `Id`.
- Save and export run `ValidatePotentiometers()` first.
- Replacing the edited part asks for confirmation when the history has entries.

## Making an edit undoable

The part editor does **not** use one action class per change. Wrap every model change in
`ExecuteEdit(() => …)`, or for a drag call `BeginEdit()` on pointer down and
`CompleteEdit()` on pointer up (`CancelEdit()` on cancel). `CompleteEdit` serializes the
before/after clones and adds a `PartSnapshotAction` only if something really changed.
Sub-editor components get `ExecuteEdit` from the cascading `CascadingPartEditorContext` (together
with the editor state, `Select` for selection changes, and `Disabled`) and must route their changes
through it. Details in [undo-redo.md](undo-redo.md#part-editor-snapshots).
