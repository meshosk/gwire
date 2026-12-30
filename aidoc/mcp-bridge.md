# AI bridge and MCP server

An AI client (Claude Desktop, Claude Code, any MCP client) can create parts and build and test
schemes in the running app. The app is static and has no backend, so the MCP server is a separate
local process that the app connects to.

```
AI client ──HTTP (MCP) http://127.0.0.1:5190/mcp──> Gwire.Mcp ──ws://127.0.0.1:5190/gwire──> Gwire app (AiBridgeService)
```

## Gwire.Mcp (server)

`Gwire.Mcp/` is a console ASP.NET Core app (`Microsoft.NET.Sdk.Web`, NuGet `ModelContextProtocol.AspNetCore`).

- `Program.cs`: MCP over HTTP (`WithHttpTransport`, `MapMcp("/mcp")`, `WithTools` for each tool class) and
  a WebSocket endpoint `/gwire`, both on `127.0.0.1`. Options (command line or environment): `--Port` (default 5190),
  `--AllowedOrigins:0=<origin>` … (default GitHub Pages, `http://localhost:5188`,
  `https://localhost:7097`, `gwire://app`). `HostOptions.ShutdownTimeout` is 2 s, so open MCP client
  streams do not keep the server running after Ctrl+C.
  A call tool filter (`WithRequestFilters`, `AddCallToolFilter`) logs every tool call as
  `[app:model][command] parameters` (category `Gwire.Mcp.Tools`), and failures as warnings. The app is
  `ClientInfo.Name` from the MCP handshake; MCP does not send the model, so it is `unknown`.
- `GwireAppConnection`: one app connection at a time (a new one replaces the old one), origin check,
  request/response matching by id, 3-minute timeout. The app
  connection also ends on `IHostApplicationLifetime.ApplicationStopping`; otherwise the server would wait for
  it and not exit.
- `CommonTools` (tools for both schemes and parts), `PartTools` (catalog parts), and `SchemeTools` (the open
  scheme, including testing), in `Tools/` (namespace `Gwire.Mcp.Tools`): one `[McpServerTool]` per tool; each only forwards its arguments to the app.
  Errors from the app become MCP tool errors (`McpException`).
- `RepoTools` is registered only when `RepoPath` in
  `Gwire.Mcp/appsettings.json` (local and git-ignored, copied from `example.appsettings.json`; read from the server's
  directory; relative to the working directory) is a
  directory with `index.json`: the repo, the local clone of the parts repository. Its tools are named `repo_*`; in tool
  descriptions "catalog" means the parts and schemes loaded in the app and "repo" the local clone. It saves the app's export into
  `parts/` or `schemes/` there, named like `build_indexes.py` renames files, and overwrites only with `overwrite`.
  `repo_rebuild_indexes` runs that script in a one-off Docker container of the repository's `docker-manager`. The load tools
  read a file there and send its JSON to the app commands `import_part` (JSON import + `SavePartAsync`) and
  `import_scheme` (JSON import + `SetCircuit`, after the unsaved-changes confirmation).
- `AiPartDefinition.cs` is linked from `Gwire/Services/AiBridge/Models/` (namespace `Gwire.Services.AiBridge.Models`), so the `create_part` schema and the
  app read the same shape. Keep that file free of Gwire types.

The app's port is fixed in `AiBridgeService.ServerUri`; change both together.

## AiBridgeService and the command classes (app)

Files in `Gwire/Services/AiBridge/` (namespace `Gwire.Services`). `AiBridgeService` is a scoped service; it creates
the command classes (`CommonCommands`, `PartCommands`, `SchemeCommands`) itself and passes them the services they
need, so they are not registered.

- The robot button (`Components/AiBridgeButton`, first in both editor toolbars, before New scheme / New part) turns `AiBridgeService` on or off. While on, it tries
  to connect every second and reconnects after a lost connection; the button shows
  `AiBridgeConnectionStatus` (off / connecting / connected). Each failed attempt logs a WebSocket error in the
  browser console; that is expected while the server is not running.
- Messages: `{ id, tool, args }` from the server, `{ id, ok, result }` or `{ id, ok, error }` back.
- The command classes `CommonCommands` (`list_tags`), `PartCommands` (catalog tools), and `SchemeCommands` (scheme and
  testing tools) derive from the abstract `AiCommandsBase`, which holds what they share (catalog lookup, pin names,
  tag/color/position checks, export, argument readers, `JsonOptions`). Each class registers its tools in its
  constructor with `Command(name, args => ...)` or `AsyncCommand(name, args => ...)`. `AiBridgeService` merges their
  `Commands` into one dictionary (a duplicate name throws) and `ExecuteAsync` looks the tool up. Throw `AiBridgeException` for anything the AI did wrong; its message goes back as the tool error.
- After each command `AiBridgeService.CommandExecuted` re-renders the scheme editor page (needed for
  changes that are not in the history, such as scheme details).
- In Chrome, a page on GitHub Pages asks once for Local Network Access before it may connect to
  `127.0.0.1`. The desktop app and localhost do not.

## Rules for commands

- Scheme changes go through the existing actions and `CascadingSchemeEditorContext.ExecuteAction`
  (see [undo-redo.md](undo-redo.md)), so they are undoable and refused while the history is frozen.
  `SchemeCommands` creates its own `CascadingSchemeEditorContext` over the same
  `EditorStateService.SchemeEditor` and scheme history, because the page may not be open.
- `connect` behaves like adding a cable and dragging both ends: `AddPartAction.CreateCable`, then a
  `MoveCablePointAction` per end (and `ChangeCableColorAction`), each its own history entry.
- `new_scheme`, `load_local_scheme`, and `import_scheme` use `CascadingSchemeEditorContext.SetCircuit` (shared with the toolbar). When
  `HasUnsavedChanges`, they show a confirmation through `ConfirmationService` and return `confirmationShown` without
  waiting, because the bridge executes one request at a time. The AI answers with `answer_confirmation` (`yes`/`no`,
  `ConfirmationService.AnswerAsync`), after asking the user unless all the changes are its own; the app cannot tell whose
  they are. The user can also click; `answer_confirmation` then returns the user's answer. While the confirmation is
  open, `AiBridgeService` refuses all other commands. If the user has another confirmation open (`IsShown`), the
  command fails, so the AI cannot answer the user's own dialog.
- Scheme elements are addressed by their index in `Circuit.Parts`, because a scheme can have several
  copies of a catalog part. Pins by label, or `#index` when the label is empty or not unique.
- `add_part` and `move_part` take an optional `rotation` (degrees, absolute); `move_part` records it as its own history entry.
  `get_scheme` returns `rotation` only for rotated parts, and `replace_part` keeps it.
- Catalog parts are addressed by `catalogIndex` (position in `GwirePartsService.Parts`, like the Add
  part dialog picks the object).
- `create_part` builds a `CircuitPart` from `AiPartDefinition` (unique non-empty pin labels, a pin in at
  most one element, tags only from `GwirePartsService.Tags`, valid potentiometers) and stores it with
  `GwirePartsService.SavePartAsync`, in IndexedDB like "Save locally"
  ([parts-catalog.md](parts-catalog.md#saved-locally)). The part editor is not involved.
- Commands that save locally show no popups: a used name is an error unless `overwrite` is true, and in a browser the
  result has a `warning` that the browser can delete the data. `update_part` and `set_part_svg` on a repository part create
  a local part and leave the repository one in the catalog.
- A scheme is saved locally only with `save_local_scheme`; building it changes just the open scheme.
  An element can show its value text (`showValue`, center `valueX`/`valueY`, default between its pins);
  `get_part` reports it as `value` (text and center) or null.
- Testing tools only read: `trace_path` uses `ConnectionPoint.FindPathTo` (same connectivity as the
  measurement pair), `get_signal` and `get_point_signal` use `CircuitSignalTracer.TraceWithPoints`
  and report dB like the point popup. Tool descriptions say the levels are illustrative
  (see [signal-tracing.md](signal-tracing.md)).

## Tools

| Area | Class | Tools |
| --- | --- | --- |
| Common | `CommonTools` | `list_tags`, `move_file_to` |
| Catalog | `PartTools` | `search_parts`, `get_part`, `create_part`, `update_part`, `set_part_svg`, `delete_local_part`, `get_svg_info`, `export_part` |
| Scheme | `SchemeTools` | `get_scheme`, `new_scheme`, `list_local_schemes`, `save_local_scheme`, `load_local_scheme`, `delete_local_scheme`, `answer_confirmation`, `set_scheme_details`, `add_part`, `move_part`, `remove_element`, `replace_part`, `get_cable_route`, `set_cable_route`, `connect`, `attach_cable`, `set_part_state`, `set_pot_position`, `set_part_value`, `export_scheme` |
| Testing | `SchemeTools` | `trace_path`, `get_signal`, `get_point_signal`, `check_scheme` |
| Repo (optional) | `RepoTools` | `repo_find_tags`, `repo_add_tags`, `repo_remove_tags`, `repo_rename_tag`, `repo_rebuild_indexes`, `repo_list_files`, `repo_load_part`, `repo_load_scheme`, `repo_save_part`, `repo_save_scheme` |

Exports: `export_scheme` and `export_part` do not return the JSON. The app answers `{ fileName, content }`
(`ObjectJsonSerializer.CreateFileName`, the same name as a download), and `CommonTools.SaveExportAsync` saves it in
`export_scheme/` or `export_part/` under the server's runtime directory (`AppContext.BaseDirectory`, created when
missing) and returns the path. An existing name gets the suffix `_1`, `_2`, … (`Name_1.scheme.json`); files are never
overwritten. `move_file_to` moves or renames a `.json` file (source and destination must end with `.json`; relative
paths are resolved against the runtime directory; `File.Move`, so an existing destination or missing directory is
an error).

SVG files: `svgFile` (`create_part`, `update_part`, `set_part_svg`, `get_svg_info`) is an absolute path or a path relative to
`<catalog>/source`; `PartTools` reads it, so the SVG goes to the app without passing through the AI. `get_svg_info`
(`Gwire.Mcp/SvgInfo.cs`) reads pin positions from pin marks: a `circle`, `ellipse`, or `rect` with
`id="pin-<label>"`, or a group with that id containing one such shape, with all transforms applied. The full
convention is in `Gwire.Mcp/README.md` (SVG pin marks).

To add a tool: add a method to the matching tool class (`CommonTools`, `PartTools`, or `SchemeTools`), a method and its `Command`/`AsyncCommand` registration in the matching command class, and a row here.

## Running

Start the server with VS Code task **Gwire: MCP server** (or `dotnet run --project Gwire.Mcp`); it
runs until stopped. The AI client does not start it.

- Claude Code reads `.mcp.json` in the repo (`"type": "http"`, `"url": "http://127.0.0.1:5190/mcp"`),
  or register it with `claude mcp add --transport http gwire http://127.0.0.1:5190/mcp`.

Then open Gwire and turn on the robot button. The AI tools work only while the server runs and the
robot button is on.
