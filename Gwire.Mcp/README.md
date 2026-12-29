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
   - terminal, from the repository root: `dotnet run --project Gwire.Mcp`, or
   - from a release: unzip `Gwire-Mcp-<version>.zip` and run `dotnet Gwire.Mcp.dll` in the `Gwire.Mcp` directory
     (one package for all platforms; needs the ASP.NET Core Runtime 10). Copy `example.appsettings.json` to
     `appsettings.json` there to set the repo.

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

### Repo

`appsettings.json` is a local setting and is not in git: copy `example.appsettings.json` to `appsettings.json` and set
`RepoPath`, the local clone of [gwire-parts-catalog](https://github.com/meshosk/gwire-parts-catalog). The file is
copied next to the server on build. A relative path such as `../gwire-parts-catalog` is relative to the working
directory (the repository root for the VS Code task). When the directory has `index.json`, the server
adds the repo tools below (`repo_*`, class `RepoTools`) and logs "Repo tools are on"; otherwise they do not exist.

### Console log

Every tool call is logged as `[app:model][command] parameters`, for example
`[claude-code:unknown][connect] {"fromIndex":3,"fromPin":"A",...}`. The app is the MCP client's name; MCP does not send
the AI model, so it is `unknown`. Failed calls are logged again as warnings with the error.

## Tools

Terms used by the tools:

- **catalog**: the parts and schemes currently loaded in the app (from the parts repository on GitHub, plus parts
  and schemes saved locally in the app). `catalogIndex` and `list_tags` refer to it.
- **repo**: the local clone of the parts repository (`RepoPath`), which the app reads only after it is pushed and
  the catalog is reloaded. The `repo_*` tools work on it.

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
| `search_parts` | `text`, `tags` | Searches the catalog (repository parts and parts saved locally in the app). |
| `get_part` | `catalogIndex` | Full part definition: pins, elements (coils, resistors, capacitors, outputs, potentiometers), and state groups. |
| `create_part` | `definition`, `svgFile`, `overwrite` | Creates a part and saves it locally in the app. A local part with the same name is replaced only with `overwrite`. Returns the new `catalogIndex`. `svgFile` (optional, instead of `svgMarkup`) is read by the server. |
| `update_part` | `catalogIndex`, `definition`, `svgFile`, `overwrite` | Saves a part built from the definition locally in place of a catalog part (a repository part stays, the result is a new local part); without new artwork it keeps its artwork with position and rotation. With an unchanged name, `repo_save_part` with `overwrite` then updates its repo file. |
| `set_part_svg` | `catalogIndex`, `svgMarkup` or `svgFile`, `overwrite` | Replaces only the artwork of a catalog part, saved like `update_part`. |
| `delete_local_part` | `catalogIndex` | Deletes a part saved locally in the app. |
| `get_svg_info` | `svgFile` | viewBox, title, and pin positions from the pin marks of an SVG file, without its content (see [SVG pin marks](#svg-pin-marks)). |
| `export_part` | `catalogIndex` | Saves the part as `*.part.json` in `export_part/` next to the server and returns the path. |

### Scheme

| Tool | Parameters | What it does |
| --- | --- | --- |
| `get_scheme` | | The scheme currently open in the app's scheme editor, as it is at the moment of the call (including unsaved changes), as a JSON object: details, parts with states, pot positions and pin connections, and cables with their number of bends. |
| `new_scheme` | `name`, `description`, `tags` | Replaces the open scheme with a new empty one; when there are unsaved changes, the app shows a confirmation first (see `answer_confirmation`). |
| `list_local_schemes` | | Schemes saved locally in the app: `file`, `name`, `description`, `tags`. |
| `save_local_scheme` | `overwrite` | Saves the open scheme locally in the app under its name; another scheme with that name is replaced only with `overwrite`. |
| `load_local_scheme` | `file` | Opens a scheme saved locally; when there are unsaved changes, the app shows a confirmation first (see `answer_confirmation`). |
| `delete_local_scheme` | `file` | Deletes a scheme saved locally in the app. |
| `answer_confirmation` | `answer` | Answers the confirmation about unsaved changes with `yes` (discard them and replace the scheme) or `no` (keep the scheme). The AI asks the user first, unless it made all the changes itself. If the user already clicked in the app, returns the user's answer. |
| `set_scheme_details` | `name`, `description`, `tags` | Changes the scheme name, description, or tags. |
| `add_part` | `catalogIndex`, `x`, `y`, `rotation` | Places a catalog part with its center at x, y, rotated clockwise in degrees (default 0). Returns the element index. |
| `move_part` | `index`, `x`, `y`, `rotation` | Moves a part and, when `rotation` is given, rotates it to that angle; connected cable ends follow. |
| `remove_element` | `index` | Removes a part or a cable; cables attached to a removed part stay with loose ends. |
| `replace_part` | `index`, `catalogIndex` | Replaces a scheme part with a copy of a catalog part at the same index and center (one undo step). Keeps the scheme's value text, values of pairs with the same type and name, pot positions, and matching active states. Disconnects its cables (their ends stay) and returns which cable end was on which old pin. |
| `get_cable_route` | `index` | The ends and bend points (`x`, `y`, `rounded`) of one cable, in scheme coordinates. |
| `set_cable_route` | `index`, `bendPoints` | Replaces all bend points of a cable (empty list: straight); one undo step. |
| `connect` | `fromIndex`, `fromPin`, `toIndex`, `toPin`, `color` | Wires two pins with a new cable. Returns the cable's element index. |
| `attach_cable` | `index`, `end`, `partIndex`, `pin` | Moves one end (`start` or `end`) of an existing cable onto a pin and connects it; the cable keeps its route and color. One undo step. |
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

### Repo (only when a repo is set)

| Tool | Parameters | What it does |
| --- | --- | --- |
| `repo_find_tags` | `text` | Returns the tags in `<repo>/tags.json` that contain the text, or all tags without text (lowercase). |
| `repo_add_tags` | `tags` | Adds new tags (lowercase) to `tags.json`; existing ones are skipped. |
| `repo_remove_tags` | `tags` | Removes tags from `tags.json`; fails with the list of files while a part or scheme still uses them. |
| `repo_rename_tag` | `from`, `to` | Renames a tag in `tags.json`, the parts, the schemes, and `schemes-index.json`; merges with an existing tag. |
| `repo_rebuild_indexes` | | Runs `docker-manager/build_indexes.py` once in Docker (image `gwire-catalog-manager`, built from `docker-manager`): renames the files and rewrites `parts-index.json` and `schemes-index.json`. Needs Docker. |
| `repo_list_files` | `kind`, `filter` | Lists only these files: `parts` (`parts/*.part.json`), `schemes` (`schemes/*.scheme.json`), and `svgs` (`*.svg` under `source/`, recursive, relative to it); `kind` picks one, `filter` is a lowercase substring. |
| `repo_load_part` | `file`, `overwrite` | Loads `<repo>/parts/<file>` into the app and saves it locally (a local part with the same name is replaced only with `overwrite`) and returns its `catalogIndex`. |
| `repo_load_scheme` | `file` | Opens `<repo>/schemes/<file>` in the scheme editor; when there are unsaved changes, the app shows a confirmation first (see `answer_confirmation`). |
| `repo_save_part` | `catalogIndex`, `overwrite` | Saves a catalog part as `<repo>/parts/<name>.part.json` and returns the path. |
| `repo_save_scheme` | `overwrite` | Saves the open scheme as `<repo>/schemes/<name>.scheme.json` and returns the path. |

The file name follows `build_indexes.py`: lowercase, spaces and commas become dashes (`Mono jack socket` becomes
`mono-jack-socket`). The tag tools write `tags.json` sorted, like the catalog manager. An existing file is replaced only with `overwrite: true`. The index files are not changed.

Signal levels are illustrative (how Gwire visualizes tone), not an electrical simulation.

Exports never overwrite a file: an existing name gets the suffix `_1`, `_2`, and so on.

## SVG pin marks

`get_svg_info` reads pin positions from marks in the SVG, so the AI does not have to read or guess the artwork:

- A pin mark is a `circle`, `ellipse`, or `rect` whose `id` is `pin-<label>`, or a group (`<g id="pin-<label>">`)
  that contains exactly one such shape. In Affinity Designer, name the layer `pin-<label>`; the export puts the name
  on the group around the shape.
- The text after `pin-` is the pin label in the part (`pin-a` gives `a`, `pin-Hot` gives `Hot`). Labels must be
  unique; use dashes instead of spaces.
- The position is the center of the shape at the solder point, after the transforms of the shape and all its
  groups. Set the part's `width` and `height` to the viewBox size, so positions can be used as they are.
- Make the marks invisible with opacity 0 or no fill and stroke, in a visible layer: Affinity does not export
  hidden layers. The server reads the SVG as XML, so invisible and hidden marks are found.
- Without marks, `get_svg_info` returns `message` and `candidates` (centers of small circles, ellipses, and rects
  with the nearest `id`); positions taken from them are guesses. `warnings` list broken marks (duplicate labels,
  `pin-` on another element, a group without exactly one shape).
- Name SVG files by category directory and description (`svg/capacitors/brown-disc-capacitor.svg`):
  `repo_list_files` (`kind: svgs`) finds them by path only.

Example (`source/svg/capacitors/brown-disc-capacitor2.svg`):

```xml
<g opacity="0">
  <g id="pin-a" transform="matrix(1,0,0,1,-1.664841,-1.963308)">
    <circle cx="132.172" cy="295.169" r="6.466"/>
  </g>
</g>
```

gives the pin `a` at (130.5, 293.2).
