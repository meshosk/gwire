using Gwire.Services;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace Gwire.Mcp;

/// <summary>
/// The MCP tools. Each one forwards its arguments to the connected Gwire app, which executes it on its own state
/// (AiBridgeCommands in the app), so changes appear in the editor and can be undone there.
/// </summary>
[McpServerToolType]
public class GwireTools(GwireAppConnection app)
{
    private const string ElementIndex = "Index of the element in the scheme, as get_scheme returns it. Indices shift after an element is removed.";
    private const string CatalogIndex = "Index of the part in the catalog, as search_parts or create_part returns it.";
    private const string Pin = "Pin label, or \"#index\" for the pin index when the label is empty or not unique.";
    private const string SignalNote = " The levels are illustrative (how Gwire visualizes tone), not an electrical simulation.";

    [McpServerTool(Name = "list_tags", ReadOnly = true), Description("Lists the tags that parts and schemes may use.")]
    public Task<string> ListTags(CancellationToken cancellationToken) =>
        app.CallAsync("list_tags", new { }, cancellationToken);

    [McpServerTool(Name = "search_parts", ReadOnly = true),
     Description("Searches the parts catalog (repository parts and parts created in this session). Returns catalogIndex, name, description, tags, and pins of each match.")]
    public Task<string> SearchParts(
        [Description("Words that must all appear in the name or description. Empty lists all parts.")] string? text,
        [Description("Tags the part must all have.")] string[]? tags,
        CancellationToken cancellationToken) =>
        app.CallAsync("search_parts", new { text, tags }, cancellationToken);

    [McpServerTool(Name = "get_part", ReadOnly = true),
     Description("Returns the full definition of a catalog part: pins, elements (coils, resistors, capacitors, outputs, potentiometers), and state groups with the pins each state connects.")]
    public Task<string> GetPart([Description(CatalogIndex)] int catalogIndex, CancellationToken cancellationToken) =>
        app.CallAsync("get_part", new { catalogIndex }, cancellationToken);

    [McpServerTool(Name = "create_part"),
     Description("Creates a new part from a definition and saves it in the app's catalog for this session, so add_part can use it at once. Use it when a needed part does not exist. Returns the new catalogIndex. The part is lost when the app is reloaded unless it is exported (export_part).")]
    public Task<string> CreatePart(AiPartDefinition definition, CancellationToken cancellationToken) =>
        app.CallAsync("create_part", new { definition }, cancellationToken);

    [McpServerTool(Name = "export_part", ReadOnly = true),
     Description("Returns a catalog part as Gwire part JSON (the *.part.json file format).")]
    public Task<string> ExportPart([Description(CatalogIndex)] int catalogIndex, CancellationToken cancellationToken) =>
        app.CallAsync("export_part", new { catalogIndex }, cancellationToken);

    [McpServerTool(Name = "get_scheme", ReadOnly = true),
     Description("Returns the scheme open in the scheme editor: name, description, tags, parts (index, name, center, value, state groups with the active state, potentiometer positions, pins and what is connected to them) and cables (index, color, what each end is connected to).")]
    public Task<string> GetScheme(CancellationToken cancellationToken) =>
        app.CallAsync("get_scheme", new { }, cancellationToken);

    [McpServerTool(Name = "new_scheme", Destructive = true),
     Description("Replaces the open scheme with a new empty one and clears its undo history. If the open scheme has unsaved changes, the user is asked to confirm in the app.")]
    public Task<string> NewScheme(
        [Description("Scheme name.")] string? name,
        [Description("Scheme description.")] string? description,
        [Description("Scheme tags; only tags from list_tags.")] string[]? tags,
        CancellationToken cancellationToken) =>
        app.CallAsync("new_scheme", new { name, description, tags }, cancellationToken);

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
        [Description(CatalogIndex)] int catalogIndex,
        [Description("X of the part center.")] float x,
        [Description("Y of the part center.")] float y,
        CancellationToken cancellationToken) =>
        app.CallAsync("add_part", new { catalogIndex, x, y }, cancellationToken);

    [McpServerTool(Name = "move_part"), Description("Moves a part so its center is at x, y. Connected cable ends follow.")]
    public Task<string> MovePart(
        [Description(ElementIndex)] int index,
        [Description("X of the part center.")] float x,
        [Description("Y of the part center.")] float y,
        CancellationToken cancellationToken) =>
        app.CallAsync("move_part", new { index, x, y }, cancellationToken);

    [McpServerTool(Name = "remove_part"), Description("Removes a part from the scheme; cables attached to it stay with loose ends.")]
    public Task<string> RemovePart([Description(ElementIndex)] int index, CancellationToken cancellationToken) =>
        app.CallAsync("remove_part", new { index }, cancellationToken);

    [McpServerTool(Name = "remove_cable"), Description("Removes a cable from the scheme.")]
    public Task<string> RemoveCable([Description(ElementIndex)] int index, CancellationToken cancellationToken) =>
        app.CallAsync("remove_cable", new { index }, cancellationToken);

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

    [McpServerTool(Name = "export_scheme", ReadOnly = true),
     Description("Returns the scheme as Gwire scheme JSON (the *.scheme.json file format).")]
    public Task<string> ExportScheme(CancellationToken cancellationToken) =>
        app.CallAsync("export_scheme", new { }, cancellationToken);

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
     Description("The coil signals at one pin, like the point popup in signal mode: role (Level, Diverted, Return) and bass/mids/treble in dB per coil, and the combined level." + SignalNote)]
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
