using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Serialization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gwire.Services.AiBridge;

/// <summary>
/// Base of the AI bridge command classes (<see cref="CommonCommands"/>, <see cref="PartCommands"/>,
/// <see cref="SchemeCommands"/>). Each class registers its tools in its constructor with <see cref="Command"/> or
/// <see cref="AsyncCommand"/>; <see cref="AiBridgeService"/> collects <see cref="Commands"/> of all of them. The base
/// also holds the lookups, checks, and argument readers the classes share.
/// Catalog parts are addressed by their index in <see cref="GwirePartsService.Parts"/> (as the Add part dialog picks
/// the object). Pins are named by label, or by "#index" in the
/// part's points when the label is empty or not unique.
/// </summary>
public abstract partial class AiCommandsBase(GwirePartsService parts)
{
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// The tools of this class by name, as registered with <see cref="Command"/> and <see cref="AsyncCommand"/>.
    /// </summary>
    public IReadOnlyDictionary<string, Func<JsonElement, Task<object?>>> Commands => commands;

    /// <summary>
    /// The parts catalog.
    /// </summary>
    protected GwirePartsService PartsService => parts;

    private readonly Dictionary<string, Func<JsonElement, Task<object?>>> commands = [];

    /// <summary>
    /// Registers a synchronous tool: <paramref name="execute"/> reads the arguments and returns the result.
    /// </summary>
    protected void Command(string tool, Func<JsonElement, object> execute) =>
        commands.Add(tool, args => Task.FromResult<object?>(execute(args)));

    /// <summary>
    /// Registers an asynchronous tool: <paramref name="execute"/> reads the arguments and returns the result.
    /// </summary>
    protected void AsyncCommand(string tool, Func<JsonElement, Task<object>> execute) =>
        commands.Add(tool, async args => await execute(args));

    /// <summary>
    /// Returns the catalog part with the given index.
    /// </summary>
    /// <exception cref="AiBridgeException">No catalog part has the index.</exception>
    protected GwirePartInfo FindCatalogPart(int catalogIndex) => catalogIndex >= 0 && catalogIndex < PartsService.Parts.Count
        ? PartsService.Parts[catalogIndex]
        : throw new AiBridgeException($"No catalog part has the index {catalogIndex}. Use search_parts.");

    /// <summary>
    /// Checks that a part or scheme can be saved locally: it has a name, and the name is not used by another local item
    /// unless it may be replaced.
    /// </summary>
    /// <param name="store">The store of <see cref="LocalLibraryService"/>.</param>
    /// <param name="kind">"part" or "scheme".</param>
    /// <param name="savedFile">The file name it is already saved under, or null.</param>
    /// <exception cref="AiBridgeException">The name is empty or used.</exception>
    protected async Task EnsureCanSaveLocallyAsync(string store, string kind, string name, string? savedFile, bool overwrite)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new AiBridgeException($"The {kind} needs a name before it can be saved locally.");
        }

        var file = ObjectJsonSerializer.CreateFileName(name, kind);
        if (!overwrite && file != savedFile && await PartsService.LocalLibrary.ExistsAsync(store, file))
        {
            throw new AiBridgeException($"'{file}' is already saved locally. Call again with overwrite true to replace it, or use another name.");
        }
    }

    /// <summary>
    /// The warning returned after saving locally in a browser, where the user is warned with a popup; null in the desktop app.
    /// </summary>
    protected string? LocalSaveWarning => PartsService.LocalLibrary.IsInBrowser
        ? "Saved only in this browser, which can delete it. Tell the user to export important work as JSON or use the desktop app."
        : null;

    /// <summary>The file name the app would download (the MCP server saves the file) and the JSON content.</summary>
    protected static async Task<object> ExportAsync<T>(T value, string name, string kind)
    {
        await using var stream = new MemoryStream();
        await ObjectJsonSerializer.ExportAsync(value, stream);
        return new { fileName = ObjectJsonSerializer.CreateFileName(name, kind), content = Encoding.UTF8.GetString(stream.ToArray()) };
    }

    /// <summary>
    /// Returns the pin's label, or "#index" when the label is empty or not unique in its part.
    /// </summary>
    protected static string PinName(ConnectionPoint point)
    {
        var index = point.Owner.Points.IndexOf(point);
        return string.IsNullOrEmpty(point.Label) || point.Owner.Points.Count(other => other.Label == point.Label) > 1
            ? $"#{index}"
            : point.Label;
    }

    /// <summary>
    /// Checks that every tag exists in the catalog.
    /// </summary>
    /// <exception cref="AiBridgeException">A tag is unknown.</exception>
    protected void ValidateTags(List<string>? tags)
    {
        if (tags?.FirstOrDefault(tag => !PartsService.Tags.Contains(tag)) is { } unknown)
        {
            throw new AiBridgeException($"Unknown tag '{unknown}'. Use list_tags.");
        }
    }

    /// <summary>
    /// Returns the potentiometer position when it is 0, 25, 50, 75, or 100.
    /// </summary>
    /// <exception cref="AiBridgeException">The position is not one of them.</exception>
    protected static int ValidatePosition(int position) => Potentiometer.Positions.Contains(position)
        ? position
        : throw new AiBridgeException("A potentiometer position must be 0, 25, 50, 75, or 100.");

    /// <summary>
    /// Returns the color when it is a #rrggbb color.
    /// </summary>
    /// <exception cref="AiBridgeException">The color is not #rrggbb.</exception>
    protected static string ValidateColor(string color) => ColorPattern().IsMatch(color)
        ? color
        : throw new AiBridgeException($"'{color}' is not a #rrggbb color.");

    /// <summary>
    /// Returns the named argument, or null when it is missing or JSON null.
    /// </summary>
    protected static JsonElement? GetArgument(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value
            : null;

    /// <summary>
    /// Returns the named string argument, or null when it is missing.
    /// </summary>
    protected static string? OptionalString(JsonElement args, string name) => GetArgument(args, name)?.GetString();

    /// <summary>
    /// Returns the named string argument.
    /// </summary>
    /// <exception cref="AiBridgeException">The argument is missing or invalid.</exception>
    protected static string RequiredString(JsonElement args, string name) =>
        OptionalString(args, name) ?? throw new AiBridgeException($"Missing argument '{name}'.");

    /// <summary>
    /// Returns the named string list argument, or null when it is missing.
    /// </summary>
    protected static List<string>? OptionalStrings(JsonElement args, string name) =>
        GetArgument(args, name)?.Deserialize<List<string>>(JsonOptions);

    /// <summary>
    /// Returns the named integer argument.
    /// </summary>
    /// <exception cref="AiBridgeException">The argument is missing or invalid.</exception>
    protected static int RequiredInt(JsonElement args, string name) =>
        GetArgument(args, name) is { } value && value.TryGetInt32(out var number)
            ? number
            : throw new AiBridgeException($"Missing or invalid integer argument '{name}'.");

    /// <summary>
    /// Returns the named integer argument, or null when it is missing.
    /// </summary>
    /// <exception cref="AiBridgeException">The argument is invalid.</exception>
    protected static int? OptionalInt(JsonElement args, string name) =>
        GetArgument(args, name) is null ? null : RequiredInt(args, name);

    /// <summary>
    /// Returns the named boolean argument, or false when it is missing.
    /// </summary>
    protected static bool OptionalBool(JsonElement args, string name) => GetArgument(args, name)?.GetBoolean() ?? false;

    /// <summary>
    /// Returns the named number argument.
    /// </summary>
    /// <exception cref="AiBridgeException">The argument is missing or invalid.</exception>
    protected static float RequiredFloat(JsonElement args, string name) =>
        GetArgument(args, name) is { } value && value.TryGetSingle(out var number)
            ? number
            : throw new AiBridgeException($"Missing or invalid number argument '{name}'.");

    /// <summary>
    /// Matches a #rrggbb color.
    /// </summary>
    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorPattern();
}
