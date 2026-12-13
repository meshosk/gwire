# Gwire.Mcp

Local [MCP](https://modelcontextprotocol.io) server that lets an AI client (Claude Code, Claude Desktop, or any MCP
client) search the Gwire parts catalog and build and test schemes in the running Gwire app.

```
AI client --HTTP (MCP) http://127.0.0.1:5190/mcp--> Gwire.Mcp --ws://127.0.0.1:5190/gwire--> Gwire app
```

The server only forwards the tools to the app; the app executes them on its own state, so every change appears in the
editor and can be undone there. Architecture details: [aidoc/mcp-bridge.md](../aidoc/mcp-bridge.md).

## Running

1. Start the server and leave it running:
   - VS Code: task **Gwire: MCP server**, or
   - terminal, from the repository root: `dotnet run --project Gwire.Mcp`

   It listens on `http://127.0.0.1:5190`. Stop it with Ctrl+C (or by stopping the task).
2. Open Gwire (GitHub Pages, the local dev server, or the desktop app) and turn on the robot button in the editor
   toolbar. The button turns green when the app is connected.
3. Connect the AI client:
   - Claude Code reads `.mcp.json` in the repository root (server `gwire`, `http://127.0.0.1:5190/mcp`), or register
     it with `claude mcp add --transport http gwire http://127.0.0.1:5190/mcp`.
   - Other clients: add an HTTP MCP server with the URL `http://127.0.0.1:5190/mcp`.

The tools work only while the server runs and the robot button is on; otherwise they answer that the app is not
connected.

### Options

Command line (`--Name value`) or environment variables:

| Option | Default | Meaning |
| --- | --- | --- |
| `--Port` | `5190` | Port of the MCP endpoint and the app WebSocket. The app's port is fixed in `AiBridgeService.ServerUri`; change both together. |
| `--AllowedOrigins:0=<origin>` ... | GitHub Pages, `http://localhost:5188`, `https://localhost:7097`, `gwire://app` | Origins of the app that may connect. |

### Console log

Every tool call is logged as `[app:model][command] parameters`, for example
`[claude-code:unknown][connect] {"fromIndex":3,"fromPin":"A",...}`. The app is the MCP client's name; MCP does not send
the AI model, so it is `unknown`. Failed calls are logged again as warnings with the error.

## Tools

Scheme elements are addressed by their index in the scheme (as `get_scheme` returns it), catalog parts by their
`catalogIndex` (as `search_parts` returns it), and pins by label or `#index`.

### Common

| Tool | Parameters | What it does |
| --- | --- | --- |
| `list_tags` | | Lists the tags that parts and schemes may use. |
| `move_file_to` | `source`, `destination` | Moves or renames a `.json` file, for example an export. Relative paths are resolved against the server directory. Returns the new path. |

### Parts

| Tool | Parameters | What it does |
| --- | --- | --- |
| `search_parts` | `text`, `tags` | Searches the catalog (repository parts and parts created in this session). |
| `get_part` | `catalogIndex` | Full part definition: pins, elements (coils, resistors, capacitors, outputs, potentiometers), and state groups. |
| `create_part` | `definition` | Creates a part and saves it in the app's catalog for this session. Returns the new `catalogIndex`. |
| `export_part` | `catalogIndex` | Saves the part as `*.part.json` in `export_part/` next to the server and returns the path. |

### Scheme

| Tool | Parameters | What it does |
| --- | --- | --- |
| `get_scheme` | | The open scheme: details, parts with states, pot positions and pin connections, and cables. |
| `new_scheme` | `name`, `description`, `tags` | Replaces the open scheme with a new empty one; asks the user in the app when there are unsaved changes. |
| `set_scheme_details` | `name`, `description`, `tags` | Changes the scheme name, description, or tags. |
| `add_part` | `catalogIndex`, `x`, `y` | Places a catalog part with its center at x, y. Returns the element index. |
| `move_part` | `index`, `x`, `y` | Moves a part; connected cable ends follow. |
| `remove_part` | `index` | Removes a part; its cables stay with loose ends. |
| `remove_cable` | `index` | Removes a cable. |
| `connect` | `fromIndex`, `fromPin`, `toIndex`, `toPin`, `color` | Wires two pins with a new cable. Returns the cable's element index. |
| `set_part_state` | `index`, `stateGroup`, `state` | Switches a part (switch position, push-pull) to a state. |
| `set_pot_position` | `index`, `potentiometer`, `position` | Turns a potentiometer to 0, 25, 50, 75, or 100 %. |
| `set_part_value` | `index`, `value` | Sets the value text shown on a part, for example "500k". |
| `export_scheme` | | Saves the scheme as `*.scheme.json` in `export_scheme/` next to the server and returns the path. |

### Testing

| Tool | Parameters | What it does |
| --- | --- | --- |
| `trace_path` | `fromIndex`, `fromPin`, `toIndex`, `toPin` | Whether and how two pins are connected, like the measurement pair in the app. |
| `get_signal` | | Signal mode summary: which coils are heard and the bass/mids/treble level at each output. |
| `get_point_signal` | `index`, `pin` | The coil signals at one pin, like the point popup in signal mode. |
| `check_scheme` | | Lists unconnected cable ends and part pins. |

Signal levels are illustrative (how Gwire visualizes tone), not an electrical simulation.

Exports never overwrite a file: an existing name gets the suffix `_1`, `_2`, and so on.
