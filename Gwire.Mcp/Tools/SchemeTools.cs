using Gwire.Services.AiBridge.Models;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace Gwire.Mcp.Tools;

/// <summary>
/// MCP tools for the scheme open in the scheme editor: building it and testing it. Each one forwards its arguments to
/// the connected Gwire app, which executes it on its own state (SchemeCommands in the app), so changes appear in the
/// editor and can be undone there.
/// </summary>
[McpServerToolType]
public class SchemeTools(GwireAppConnection app)
{
    private const string ElementIndex = "Element index of the part or cable, from get_scheme; indices shift after a removal.";
    private const string Pin = "Pin label, or \"#index\" when it is empty or not unique.";
    private const string SignalNote = " Levels are illustrative, not an electrical simulation.";

    [McpServerTool(Name = "get_scheme", ReadOnly = true),
     Description("Returns the open scheme with unsaved changes: name, description, tags, parts (index, name, center, rotation when not 0, value, state groups with the active state, pot positions, pins and what they are connected to), and cables (index, name, color, number of bends, what each end is connected to).")]
    public Task<string> GetScheme(CancellationToken cancellationToken) =>
        app.CallAsync("get_scheme", new { }, cancellationToken);

    [McpServerTool(Name = "new_scheme", Destructive = true),
     Description("Replaces the open scheme with an empty one and clears the undo history. With unsaved changes the app asks first; reply with answer_confirmation.")]
    public Task<string> NewScheme(
        [Description("Scheme name.")] string? name,
        [Description("Scheme description.")] string? description,
        [Description("Scheme tags, only from list_tags.")] string[]? tags,
        CancellationToken cancellationToken) =>
        app.CallAsync("new_scheme", new { name, description, tags }, cancellationToken);

    [McpServerTool(Name = "answer_confirmation", Destructive = true),
     Description("Answers the app's confirmation about unsaved changes, shown by new_scheme, load_local_scheme, or repo_load_scheme: yes discards them for good and replaces the scheme, no keeps it. Ask the user first, unless you are sure you made all the changes yourself. If the user already clicked, returns their answer.")]
    public Task<string> AnswerConfirmation(
        [Description("yes or no.")] string answer,
        CancellationToken cancellationToken) =>
        app.CallAsync("answer_confirmation", new { answer }, cancellationToken);

    [McpServerTool(Name = "list_local_schemes", ReadOnly = true),
     Description("Lists the schemes saved locally in the app: file, name, description, and tags.")]
    public Task<string> ListLocalSchemes(CancellationToken cancellationToken) =>
        app.CallAsync("list_local_schemes", new { }, cancellationToken);

    [McpServerTool(Name = "save_local_scheme"),
     Description("Saves the open scheme locally in the app under its name and clears the undo history. Call it when a scheme you built is finished. Returns the file name, and a warning when the browser may delete the data.")]
    public Task<string> SaveLocalScheme(
        [Description("Replace another local scheme with this name.")] bool overwrite,
        CancellationToken cancellationToken) =>
        app.CallAsync("save_local_scheme", new { overwrite }, cancellationToken);

    [McpServerTool(Name = "load_local_scheme", Destructive = true),
     Description("Opens a locally saved scheme. With unsaved changes the app asks first; reply with answer_confirmation.")]
    public Task<string> LoadLocalScheme(
        [Description("File name from list_local_schemes.")] string file,
        CancellationToken cancellationToken) =>
        app.CallAsync("load_local_scheme", new { file }, cancellationToken);

    [McpServerTool(Name = "delete_local_scheme", Destructive = true),
     Description("Deletes a locally saved scheme for good. Ask the user first, unless you are sure you made it. If open, it stays open, unsaved.")]
    public Task<string> DeleteLocalScheme(
        [Description("File name from list_local_schemes.")] string file,
        CancellationToken cancellationToken) =>
        app.CallAsync("delete_local_scheme", new { file }, cancellationToken);

    [McpServerTool(Name = "set_scheme_details"),
     Description("Changes the scheme name, description, or tags; omitted ones stay. Not undoable.")]
    public Task<string> SetSchemeDetails(
        [Description("Scheme name.")] string? name,
        [Description("Scheme description.")] string? description,
        [Description("Scheme tags, only from list_tags.")] string[]? tags,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_scheme_details", new { name, description, tags }, cancellationToken);

    [McpServerTool(Name = "add_part"),
     Description("Places a copy of a catalog part in the scheme. Parts are typically a few hundred scheme units big. Returns its element index.")]
    public Task<string> AddPart(
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        [Description("X of the part center in the scheme.")] float x,
        [Description("Y of the part center in the scheme.")] float y,
        [Description("Clockwise rotation around the center, whole degrees, default 0.")] int? rotation = null,
        CancellationToken cancellationToken = default) =>
        app.CallAsync("add_part", new { catalogIndex, x, y, rotation }, cancellationToken);

    [McpServerTool(Name = "move_part"), Description("Moves and optionally rotates a part; connected cable ends follow.")]
    public Task<string> MovePart(
        [Description(ElementIndex)] int index,
        [Description("X of the part center in the scheme.")] float x,
        [Description("Y of the part center in the scheme.")] float y,
        [Description("New clockwise rotation around the center, whole degrees, not added to the current one. Omit to keep it.")] int? rotation = null,
        CancellationToken cancellationToken = default) =>
        app.CallAsync("move_part", new { index, x, y, rotation }, cancellationToken);

    [McpServerTool(Name = "remove_element"),
     Description("Removes a part or cable. Cables of a removed part stay with loose ends.")]
    public Task<string> RemoveElement([Description(ElementIndex)] int index, CancellationToken cancellationToken) =>
        app.CallAsync("remove_element", new { index }, cancellationToken);

    [McpServerTool(Name = "get_cable_route", ReadOnly = true),
     Description("Returns the positions of both ends and the bend points (x, y, rounded) of a cable in scheme coordinates.")]
    public Task<string> GetCableRoute([Description(ElementIndex)] int index, CancellationToken cancellationToken) =>
        app.CallAsync("get_cable_route", new { index }, cancellationToken);

    [McpServerTool(Name = "set_cable_route"),
     Description("Replaces all bend points of a cable; an empty list makes it straight.")]
    public Task<string> SetCableRoute(
        [Description(ElementIndex)] int index,
        [Description("All bend points, in order from the first end to the second.")] List<AiBendPoint> bendPoints,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_cable_route", new { index, bendPoints }, cancellationToken);

    [McpServerTool(Name = "connect"),
     Description("Wires two pins with a new cable. Returns its element index.")]
    public Task<string> Connect(
        [Description("Element index of the first part.")] int fromIndex,
        [Description(Pin)] string fromPin,
        [Description("Element index of the second part.")] int toIndex,
        [Description(Pin)] string toPin,
        [Description("Cable color #rrggbb, for example #000000 ground (default), #ff0000 hot.")] string? color,
        CancellationToken cancellationToken) =>
        app.CallAsync("connect", new { fromIndex, fromPin, toIndex, toPin, color }, cancellationToken);

    [McpServerTool(Name = "replace_part"),
     Description("Replaces a scheme part with a catalog part at the same index, center, and rotation. Keeps the value text, values of elements with the same type and name, positions of pots with the same name, and active states with the same group and state labels. Its cables are disconnected, their ends stay in place. Returns disconnected (the old pin of each cable end), oldStates, keptStates, and the new pins; reconnect the ends with attach_cable.")]
    public Task<string> ReplacePart(
        [Description(ElementIndex)] int index,
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        CancellationToken cancellationToken) =>
        app.CallAsync("replace_part", new { index, catalogIndex }, cancellationToken);

    [McpServerTool(Name = "attach_cable"),
     Description("Moves one end of an existing cable to a pin and connects it there instead of where it was. The cable keeps its route and color.")]
    public Task<string> AttachCable(
        [Description("Element index of the cable.")] int index,
        [Description("Cable end: start or end, as in replace_part (the first or second end in get_scheme).")] string end,
        [Description("Element index of the part.")] int partIndex,
        [Description(Pin)] string pin,
        CancellationToken cancellationToken) =>
        app.CallAsync("attach_cable", new { index, end, partIndex, pin }, cancellationToken);

    [McpServerTool(Name = "set_part_state"),
     Description("Switches a part (switch, push-pull) to a state of one of its state groups.")]
    public Task<string> SetPartState(
        [Description(ElementIndex)] int index,
        [Description("State group label; optional when the part has one group.")] string? stateGroup,
        [Description("Label of the new state.")] string state,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_part_state", new { index, stateGroup, state }, cancellationToken);

    [McpServerTool(Name = "set_pot_position"), Description("Turns a potentiometer of a part.")]
    public Task<string> SetPotentiometerPosition(
        [Description(ElementIndex)] int index,
        [Description("Potentiometer name; optional when the part has one.")] string? potentiometer,
        [Description("New position in %: 0, 25, 50, 75, or 100.")] int position,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_pot_position", new { index, potentiometer, position }, cancellationToken);

    [McpServerTool(Name = "set_part_value"), Description("Sets the value text shown on a part, for example \"500k\".")]
    public Task<string> SetPartValue(
        [Description(ElementIndex)] int index,
        [Description("Value text. Empty removes it.")] string? value,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_part_value", new { index, value }, cancellationToken);

    [McpServerTool(Name = "export_scheme"),
     Description("Saves the open scheme as a .scheme.json file in export_scheme next to the server and returns the path. To save into the repo use repo_save_scheme, available when a repo is set.")]
    public async Task<string> ExportScheme(CancellationToken cancellationToken) =>
        await CommonTools.SaveExportAsync(await app.CallAsync("export_scheme", new { }, cancellationToken), "scheme", cancellationToken);

    [McpServerTool(Name = "trace_path", ReadOnly = true),
     Description("Finds whether and how two pins are connected through cables, switch contacts closed in the active states, and elements. Returns the pins on the path.")]
    public Task<string> TracePath(
        [Description(ElementIndex)] int fromIndex,
        [Description(Pin)] string fromPin,
        [Description(ElementIndex)] int toIndex,
        [Description(Pin)] string toPin,
        CancellationToken cancellationToken) =>
        app.CallAsync("trace_path", new { fromIndex, fromPin, toIndex, toPin }, cancellationToken);

    [McpServerTool(Name = "get_signal", ReadOnly = true),
     Description("For the current switch states and pot positions: which coils are heard and the bass/mids/treble level in dB at each output." + SignalNote)]
    public Task<string> GetSignal(CancellationToken cancellationToken) =>
        app.CallAsync("get_signal", new { }, cancellationToken);

    [McpServerTool(Name = "get_point_signal", ReadOnly = true),
     Description("The signal at one pin: bass/mids/treble in dB per coil and combined." + SignalNote)]
    public Task<string> GetPointSignal(
        [Description(ElementIndex)] int index,
        [Description(Pin)] string pin,
        CancellationToken cancellationToken) =>
        app.CallAsync("get_point_signal", new { index, pin }, cancellationToken);

    [McpServerTool(Name = "check_scheme", ReadOnly = true),
     Description("Lists loose cable ends and unconnected part pins.")]
    public Task<string> CheckScheme(CancellationToken cancellationToken) =>
        app.CallAsync("check_scheme", new { }, cancellationToken);
}
