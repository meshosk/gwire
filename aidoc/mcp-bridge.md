# AI bridge and MCP server

An AI client (Claude Desktop, Claude Code, any MCP client) can create parts and build and test
schemes in the running app. The app is static and has no backend, so the MCP server is a separate
local process that the app connects to.

```
AI client ──HTTP (MCP) http://127.0.0.1:5190/mcp──> Gwire.Mcp ──ws://127.0.0.1:5190/gwire──> Gwire app (AiBridgeService)
```

## Gwire.Mcp (server)

`Gwire.Mcp/` is a console ASP.NET Core app (`Microsoft.NET.Sdk.Web`, NuGet `ModelContextProtocol.AspNetCore`).

- `Program.cs`: MCP over HTTP (`WithHttpTransport`, `MapMcp("/mcp")`, `WithTools<GwireTools>`) and
  a WebSocket endpoint `/gwire`, both on `127.0.0.1`. Options (command line or environment): `--Port` (default 5190),
  `--AllowedOrigins:0=<origin>` … (default GitHub Pages, `http://localhost:5188`,
  `https://localhost:7097`, `gwire://app`). `HostOptions.ShutdownTimeout` is 2 s, so open MCP client
  streams do not keep the server running after Ctrl+C.
- `GwireAppConnection`: one app connection at a time (a new one replaces the old one), origin check,
  request/response matching by id, 3-minute timeout (long enough for a confirmation in the app). The app
  connection also ends on `IHostApplicationLifetime.ApplicationStopping`; otherwise the server would wait for
  it and not exit.
- `GwireTools`: one `[McpServerTool]` per tool; each only forwards its arguments to the app.
  Errors from the app become MCP tool errors (`McpException`).
- `AiPartDefinition.cs` is linked from `Gwire/Services/AiBridge/`, so the `create_part` schema and the
  app read the same shape. Keep that file free of Gwire types.

The app's port is fixed in `AiBridgeService.ServerUri`; change both together.

## AiBridgeService and AiBridgeCommands (app)

Files in `Gwire/Services/AiBridge/` (namespace `Gwire.Services`), registered as scoped services.

- The robot button in the `MainLayout` header turns `AiBridgeService` on or off. While on, it tries
  to connect every second and reconnects after a lost connection; the button shows
  `AiBridgeStatus` (off / connecting / connected). Each failed attempt logs a WebSocket error in the
  browser console; that is expected while the server is not running.
- Messages: `{ id, tool, args }` from the server, `{ id, ok, result }` or `{ id, ok, error }` back.
- `AiBridgeCommands.ExecuteAsync` executes the tools on the app's own state. Throw
  `AiBridgeException` for anything the AI did wrong; its message goes back as the tool error.
- After each command `AiBridgeService.CommandExecuted` re-renders the scheme editor page (needed for
  changes that are not in the history, such as scheme details).
- In Chrome, a page on GitHub Pages asks once for Local Network Access before it may connect to
  `127.0.0.1`. The desktop app and localhost do not.

## Rules for commands

- Scheme changes go through the existing actions and `CascadingSchemeEditorContext.ExecuteAction`
  (see [undo-redo.md](undo-redo.md)), so they are undoable and refused while the history is frozen.
  `AiBridgeCommands` creates its own `CascadingSchemeEditorContext` over the same
  `EditorStateService.SchemeEditor` and scheme history, because the page may not be open.
- `connect` behaves like adding a cable and dragging both ends: `AddPartAction.CreateCable`, then a
  `MoveCablePointAction` per end (and `ChangeCableColorAction`), each its own history entry.
- `new_scheme` uses `CascadingSchemeEditorContext.SetCircuit` (shared with the toolbar) and asks the
  user through `ConfirmationService` when `HasUnsavedChanges`.
- Scheme elements are addressed by their index in `Circuit.Parts`, because copies of a catalog part
  share one `CircuitPart.Id`. Pins by label, or `#index` when the label is empty or not unique.
- Catalog parts are addressed by `catalogIndex` (position in `GwirePartsService.Parts`, like the Add
  part dialog picks the object), not by Id, because catalog files can share one Id (see `todo.md`).
- `create_part` builds a `CircuitPart` from `AiPartDefinition` (unique non-empty pin labels, a pin in at
  most one element, tags only from `GwirePartsService.Tags`, valid potentiometers) and stores it with
  `GwirePartsService.SavePart`, in memory like "Save locally". The part editor is not involved.
- Testing tools only read: `trace_path` uses `ConnectionPoint.FindPathTo` (same connectivity as the
  measurement pair), `get_signal` and `get_point_signal` use `CircuitSignalTracer.TraceWithPoints`
  and report dB like the point popup. Tool descriptions say the levels are illustrative
  (see [signal-tracing.md](signal-tracing.md)).

## Tools

| Area | Tools |
| --- | --- |
| Catalog | `list_tags`, `search_parts`, `get_part`, `create_part`, `export_part` |
| Scheme | `get_scheme`, `new_scheme`, `set_scheme_details`, `add_part`, `move_part`, `remove_part`, `remove_cable`, `connect`, `set_part_state`, `set_pot_position`, `set_part_value`, `export_scheme` |
| Testing | `trace_path`, `get_signal`, `get_point_signal`, `check_scheme` |

To add a tool: add a method to `GwireTools`, a case in `AiBridgeCommands.ExecuteAsync`, and a row here.

## Running

Start the server with VS Code task **Gwire: MCP server** (or `dotnet run --project Gwire.Mcp`); it
runs until stopped. The AI client does not start it.

- Claude Code reads `.mcp.json` in the repo (`"type": "http"`, `"url": "http://127.0.0.1:5190/mcp"`),
  or register it with `claude mcp add --transport http gwire http://127.0.0.1:5190/mcp`.

Then open Gwire and turn on the robot button. The AI tools work only while the server runs and the
robot button is on.
