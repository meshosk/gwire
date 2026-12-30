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
    private const string ElementIndex = "Index of the element in the scheme, as get_scheme returns it. Indices shift after an element is removed.";
    private const string Pin = "Pin label, or \"#index\" for the pin index when the label is empty or not unique.";
    private const string SignalNote = " The levels are illustrative (how Gwire visualizes tone), not an electrical simulation.";

    [McpServerTool(Name = "get_scheme", ReadOnly = true),
     Description("Returns the scheme currently open in the app's scheme editor, as it is at the moment of the call (including unsaved changes), as a JSON object: name, description, tags, parts (index, name, center, rotation in degrees when it is not 0, value, state groups with the active state, potentiometer positions, pins and what is connected to them) and cables (index, name, color, number of bends, what each end is connected to). It does not read a saved file or the catalog.")]
    public Task<string> GetScheme(CancellationToken cancellationToken) =>
        app.CallAsync("get_scheme", new { }, cancellationToken);

    [McpServerTool(Name = "new_scheme", Destructive = true),
     Description("Replaces the open scheme with a new empty one and clears its undo history. If the open scheme has unsaved changes, the app shows a confirmation and the scheme is replaced only after it is answered; see answer_confirmation.")]
    public Task<string> NewScheme(
        [Description("Scheme name.")] string? name,
        [Description("Scheme description.")] string? description,
        [Description("Scheme tags; only tags from list_tags.")] string[]? tags,
        CancellationToken cancellationToken) =>
        app.CallAsync("new_scheme", new { name, description, tags }, cancellationToken);

    [McpServerTool(Name = "answer_confirmation", Destructive = true),
     Description("Answers the confirmation about unsaved changes that new_scheme, load_local_scheme, or repo_load_scheme showed in the app. yes discards the changes and replaces the scheme (cannot be undone); no keeps the open scheme. If you made all the unsaved changes yourself in this conversation, answer without asking. If the user made some of them or you are not sure, ask the user first. The user can also click the answer in the app; then this returns the user's answer instead of yours.")]
    public Task<string> AnswerConfirmation(
        [Description("yes or no.")] string answer,
        CancellationToken cancellationToken) =>
        app.CallAsync("answer_confirmation", new { answer }, cancellationToken);

    [McpServerTool(Name = "list_local_schemes", ReadOnly = true),
     Description("Lists the schemes saved locally in the app: file, name, description, and tags.")]
    public Task<string> ListLocalSchemes(CancellationToken cancellationToken) =>
        app.CallAsync("list_local_schemes", new { }, cancellationToken);

    [McpServerTool(Name = "save_local_scheme"),
     Description("Saves the open scheme locally in the app under its name, so it stays after a reload; clears its undo history. Call it when a scheme you built is finished. Another local scheme with the same name is replaced only with overwrite. Returns the file name, and a warning when the app runs in a browser, which can delete the data.")]
    public Task<string> SaveLocalScheme(
        [Description("Replace another local scheme with the same name.")] bool overwrite,
        CancellationToken cancellationToken) =>
        app.CallAsync("save_local_scheme", new { overwrite }, cancellationToken);

    [McpServerTool(Name = "load_local_scheme", Destructive = true),
     Description("Opens a scheme saved locally in the app. If the open scheme has unsaved changes, the app shows a confirmation and the scheme is replaced only after it is answered; see answer_confirmation.")]
    public Task<string> LoadLocalScheme(
        [Description("File name, as list_local_schemes returns it.")] string file,
        CancellationToken cancellationToken) =>
        app.CallAsync("load_local_scheme", new { file }, cancellationToken);

    [McpServerTool(Name = "delete_local_scheme", Destructive = true),
     Description("Deletes a scheme saved locally in the app; cannot be undone. If the user made the scheme or you are not sure, ask the user first. If it is open in the editor, it stays open, unsaved.")]
    public Task<string> DeleteLocalScheme(
        [Description("File name, as list_local_schemes returns it.")] string file,
        CancellationToken cancellationToken) =>
        app.CallAsync("delete_local_scheme", new { file }, cancellationToken);

    [McpServerTool(Name = "set_scheme_details"),
     Description("Changes the scheme name, description, or tags. Omitted values stay. Not recorded in the undo history, like the details panel.")]
    public Task<string> SetSchemeDetails(
        [Description("Scheme name.")] string? name,
        [Description("Scheme description.")] string? description,
        [Description("Scheme tags; only tags from list_tags.")] string[]? tags,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_scheme_details", new { name, description, tags }, cancellationToken);

    [McpServerTool(Name = "add_part"),
     Description("Places a copy of a catalog part in the scheme with its center at x, y (scheme units; parts are typically a few hundred units big). Returns the element index.")]
    public Task<string> AddPart(
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        [Description("X of the part center.")] float x,
        [Description("Y of the part center.")] float y,
        [Description("Clockwise rotation around the center in whole degrees. Default 0.")] int? rotation = null,
        CancellationToken cancellationToken = default) =>
        app.CallAsync("add_part", new { catalogIndex, x, y, rotation }, cancellationToken);

    [McpServerTool(Name = "move_part"), Description("Moves a part so its center is at x, y, and optionally rotates it around the center. Connected cable ends follow.")]
    public Task<string> MovePart(
        [Description(ElementIndex)] int index,
        [Description("X of the part center.")] float x,
        [Description("Y of the part center.")] float y,
        [Description("The new clockwise rotation in whole degrees (absolute, not added to the current one). Omit to keep it.")] int? rotation = null,
        CancellationToken cancellationToken = default) =>
        app.CallAsync("move_part", new { index, x, y, rotation }, cancellationToken);

    [McpServerTool(Name = "remove_element"),
     Description("Removes a part or a cable from the scheme currently open in the scheme editor; cables attached to a removed part stay with loose ends.")]
    public Task<string> RemoveElement([Description(ElementIndex)] int index, CancellationToken cancellationToken) =>
        app.CallAsync("remove_element", new { index }, cancellationToken);

    [McpServerTool(Name = "get_cable_route", ReadOnly = true),
     Description("Returns the route of one cable of the scheme currently open in the scheme editor: the positions of its two ends and its bend points (x, y, rounded), in scheme coordinates. get_scheme gives only the number of bends.")]
    public Task<string> GetCableRoute([Description(ElementIndex)] int index, CancellationToken cancellationToken) =>
        app.CallAsync("get_cable_route", new { index }, cancellationToken);

    [McpServerTool(Name = "set_cable_route"),
     Description("Replaces all bend points of a cable of the scheme currently open in the scheme editor, in order from the first end to the second; adds, moves, and removes bends and sets their corner style. An empty list makes the cable straight. One undo step.")]
    public Task<string> SetCableRoute(
        [Description(ElementIndex)] int index,
        [Description("The bend points in order from the first end to the second.")] List<AiBendPoint> bendPoints,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_cable_route", new { index, bendPoints }, cancellationToken);

    [McpServerTool(Name = "connect"),
     Description("Wires two pins of parts in the scheme with a new cable. Returns the cable's element index.")]
    public Task<string> Connect(
        [Description("Element index of the first part.")] int fromIndex,
        [Description(Pin)] string fromPin,
        [Description("Element index of the second part.")] int toIndex,
        [Description(Pin)] string toPin,
        [Description("Cable color #rrggbb, for example #000000 ground, #ff0000 hot. Default black.")] string? color,
        CancellationToken cancellationToken) =>
        app.CallAsync("connect", new { fromIndex, fromPin, toIndex, toPin, color }, cancellationToken);

    [McpServerTool(Name = "replace_part"),
     Description("Replaces a part of the scheme with a copy of a catalog part (for example its current version) at the same element index, center, and rotation, as one undo step. The new part keeps the scheme's value text, the values of elements with the same type and name, the positions of potentiometers with the same name, and the active states whose group and state labels it also has. All cables of the old part are disconnected and their ends stay where they were. Returns disconnected (which old pin each cable end, as cable index and end start or end, or another part's pin was on), oldStates, keptStates, and the new part's pins. Then reconnect each cable end with attach_cable.")]
    public Task<string> ReplacePart(
        [Description(ElementIndex)] int index,
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        CancellationToken cancellationToken) =>
        app.CallAsync("replace_part", new { index, catalogIndex }, cancellationToken);

    [McpServerTool(Name = "attach_cable"),
     Description("Moves one end of an existing cable onto a pin of a part and connects it there, like dragging the end onto the pin; the end is first disconnected from where it was. The cable keeps its route and color. One undo step.")]
    public Task<string> AttachCable(
        [Description("Element index of the cable.")] int index,
        [Description("Which end of the cable: start or end (as replace_part returns it; the first and second end in get_scheme).")] string end,
        [Description("Element index of the part.")] int partIndex,
        [Description(Pin)] string pin,
        CancellationToken cancellationToken) =>
        app.CallAsync("attach_cable", new { index, end, partIndex, pin }, cancellationToken);

    [McpServerTool(Name = "set_part_state"),
     Description("Switches a part (switch position, push-pull) to a state of one of its state groups.")]
    public Task<string> SetPartState(
        [Description(ElementIndex)] int index,
        [Description("State group label; may be omitted when the part has one state group.")] string? stateGroup,
        [Description("State label.")] string state,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_part_state", new { index, stateGroup, state }, cancellationToken);

    [McpServerTool(Name = "set_pot_position"), Description("Turns a potentiometer of a part to 0, 25, 50, 75, or 100 %.")]
    public Task<string> SetPotentiometerPosition(
        [Description(ElementIndex)] int index,
        [Description("Potentiometer name; may be omitted when the part has one.")] string? potentiometer,
        [Description("0, 25, 50, 75, or 100.")] int position,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_pot_position", new { index, potentiometer, position }, cancellationToken);

    [McpServerTool(Name = "set_part_value"), Description("Sets the value text shown on a part in the scheme, for example \"500k\".")]
    public Task<string> SetPartValue(
        [Description(ElementIndex)] int index,
        [Description("Value text; empty removes it.")] string? value,
        CancellationToken cancellationToken) =>
        app.CallAsync("set_part_value", new { index, value }, cancellationToken);

    [McpServerTool(Name = "export_scheme"),
     Description("Saves the scheme as Gwire scheme JSON (the *.scheme.json file format) in the export_scheme directory next to the server and returns the file path. Use move_file_to to move or rename it. To save into the repo, use repo_save_scheme instead (available only when a repo is set).")]
    public async Task<string> ExportScheme(CancellationToken cancellationToken) =>
        await CommonTools.SaveExportAsync(await app.CallAsync("export_scheme", new { }, cancellationToken), "scheme", cancellationToken);

    [McpServerTool(Name = "trace_path", ReadOnly = true),
     Description("Finds whether and how two pins are connected through cables, closed switch contacts in the active states, and elements, like the measurement pair in the app. Returns the path as a list of pins.")]
    public Task<string> TracePath(
        [Description(ElementIndex)] int fromIndex,
        [Description(Pin)] string fromPin,
        [Description(ElementIndex)] int toIndex,
        [Description(Pin)] string toPin,
        CancellationToken cancellationToken) =>
        app.CallAsync("trace_path", new { fromIndex, fromPin, toIndex, toPin }, cancellationToken);

    [McpServerTool(Name = "get_signal", ReadOnly = true),
     Description("Signal mode summary for the current switch states and pot positions: whether each coil is heard, and the bass/mids/treble level in dB at each output." + SignalNote)]
    public Task<string> GetSignal(CancellationToken cancellationToken) =>
        app.CallAsync("get_signal", new { }, cancellationToken);

    [McpServerTool(Name = "get_point_signal", ReadOnly = true),
     Description("The coil signals at one pin, like the point popup in signal mode: bass/mids/treble in dB per coil, and the combined level." + SignalNote)]
    public Task<string> GetPointSignal(
        [Description(ElementIndex)] int index,
        [Description(Pin)] string pin,
        CancellationToken cancellationToken) =>
        app.CallAsync("get_point_signal", new { index, pin }, cancellationToken);

    [McpServerTool(Name = "check_scheme", ReadOnly = true),
     Description("Lists cable ends that are not connected and part pins with nothing connected.")]
    public Task<string> CheckScheme(CancellationToken cancellationToken) =>
        app.CallAsync("check_scheme", new { }, cancellationToken);
}
