using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Serialization;
using Gwire.Services.AiBridge.Models;
using System.Text;
using System.Text.Json;

namespace Gwire.Services.AiBridge;

/// <summary>
/// AI bridge commands for the parts catalog in <see cref="GwirePartsService"/>: search_parts, get_part, create_part,
/// update_part, export_part, import_part (repo_load_part on the MCP server), set_part_svg, and delete_local_part.
/// </summary>
public class PartCommands : AiCommandsBase
{
    private readonly EditorStateService editorState;

    /// <summary>
    /// Registers the catalog tools.
    /// </summary>
    public PartCommands(EditorStateService editorState, GwirePartsService parts) : base(parts)
    {
        this.editorState = editorState;
        Command("search_parts", args => SearchParts(OptionalString(args, "text"), OptionalStrings(args, "tags")));
        Command("get_part", args => GetPart(RequiredInt(args, "catalogIndex")));
        AsyncCommand("create_part", args => SavePartAsync(BuildPart(args.GetProperty("definition").Deserialize<AiPartDefinition>(JsonOptions)
            ?? throw new AiBridgeException("Missing argument 'definition'.")), null, OptionalBool(args, "overwrite")));
        AsyncCommand("update_part", args => UpdatePartAsync(RequiredInt(args, "catalogIndex"),
            args.GetProperty("definition").Deserialize<AiPartDefinition>(JsonOptions)
            ?? throw new AiBridgeException("Missing argument 'definition'."), OptionalBool(args, "overwrite")));
        AsyncCommand("export_part", args => ExportPartAsync(RequiredInt(args, "catalogIndex")));
        AsyncCommand("import_part", args => ImportPartAsync(RequiredString(args, "content"), OptionalBool(args, "overwrite")));
        AsyncCommand("set_part_svg", args => SetPartSvgAsync(RequiredInt(args, "catalogIndex"), RequiredString(args, "svgMarkup"),
            OptionalBool(args, "overwrite")));
        AsyncCommand("delete_local_part", args => DeleteLocalPartAsync(RequiredInt(args, "catalogIndex")));
    }

    /// <summary>
    /// search_parts: catalog parts whose name or description contains all words of the text and that have all the tags,
    /// sorted by name.
    /// </summary>
    private object SearchParts(string? text, List<string>? tags)
    {
        var terms = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return PartsService.Parts.Select((info, catalogIndex) => (part: info.Part, info.IsLocal, catalogIndex))
            .Where(entry => (tags ?? []).All(tag => entry.part.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)))
            .Where(entry => terms.All(term => entry.part.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || entry.part.Description.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(entry => entry.part.Name, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new
            {
                entry.catalogIndex,
                name = entry.part.Name,
                description = entry.part.Description,
                tags = entry.part.Tags,
                fromRepository = !entry.IsLocal,
                pins = entry.part.Points.Select(PinName)
            })
            .ToList();
    }

    /// <summary>
    /// get_part: the full definition of a catalog part.
    /// </summary>
    private object GetPart(int catalogIndex)
    {
        var info = FindCatalogPart(catalogIndex);
        return DescribePart(info.Part, !info.IsLocal, catalogIndex);
    }

    /// <summary>
    /// Saves the part locally with <see cref="GwirePartsService.SavePartAsync"/>, like "Save locally" in the part editor,
    /// so add_part can use it at once. Returns its catalogIndex.
    /// </summary>
    /// <param name="existing">The catalog part it was made from; a local one is replaced when the name stays. Null for a new part.</param>
    /// <exception cref="AiBridgeException">The name is used by another local part and <paramref name="overwrite"/> is false.</exception>
    private async Task<object> SavePartAsync(CircuitPart part, GwirePartInfo? existing, bool overwrite)
    {
        await EnsureCanSaveLocallyAsync(LocalLibraryService.Parts, "part", part.Name,
            existing is { IsLocal: true } ? existing.File : null, overwrite);
        return new { catalogIndex = PartsService.Parts.IndexOf(await PartsService.SavePartAsync(part)), warning = LocalSaveWarning };
    }

    /// <summary>
    /// update_part: saves a part built from the definition locally instead of a local part, or as a local copy of a
    /// repository part. Without new artwork (svgMarkup) it keeps the artwork, position, and rotation.
    /// With a new name the part under the old name stays, like in the part editor.
    /// </summary>
    private Task<object> UpdatePartAsync(int catalogIndex, AiPartDefinition definition, bool overwrite)
    {
        var existing = FindCatalogPart(catalogIndex);
        var part = BuildPart(definition);
        if (string.IsNullOrEmpty(definition.SvgMarkup))
        {
            part.SvgMarkup = existing.Part.SvgMarkup;
            part.SvgLocalPosition = existing.Part.SvgLocalPosition;
            part.SvgRotation = existing.Part.SvgRotation;
        }
        return SavePartAsync(part, existing, overwrite);
    }

    /// <summary>
    /// Builds a part of create_part and update_part from its definition.
    /// </summary>
    /// <exception cref="AiBridgeException">The definition is invalid.</exception>
    private CircuitPart BuildPart(AiPartDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Name))
        {
            throw new AiBridgeException("The part needs a name.");
        }
        ValidateTags(definition.Tags);
        if (definition.Width <= 0 || definition.Height <= 0)
        {
            throw new AiBridgeException("Width and height must be positive.");
        }
        if (definition.Pins.Any(pin => string.IsNullOrWhiteSpace(pin.Label)))
        {
            throw new AiBridgeException("Every pin needs a label.");
        }
        if (definition.Pins.GroupBy(pin => pin.Label).FirstOrDefault(group => group.Count() > 1) is { } duplicate)
        {
            throw new AiBridgeException($"The pin label '{duplicate.Key}' is used more than once.");
        }

        var part = new CircuitPart
        {
            Name = definition.Name,
            Description = definition.Description,
            Tags = [.. definition.Tags],
            Width = definition.Width,
            Height = definition.Height,
            SvgMarkup = definition.SvgMarkup ?? string.Empty,
            SvgLocalPosition = new Point(definition.SvgX, definition.SvgY),
            SvgRotation = definition.SvgRotation,
            CustomTextValue = string.IsNullOrWhiteSpace(definition.CustomTextValue) ? null : definition.CustomTextValue,
            ValuePosition = new Point(definition.ValueX, definition.ValueY)
        };
        var points = new Dictionary<string, ConnectionPoint>();
        foreach (var pin in definition.Pins)
        {
            var point = new ConnectionPoint(part) { Label = pin.Label, LocalPosition = new Point(pin.X, pin.Y) };
            points.Add(pin.Label, point);
            part.AddPoint(point);
        }

        ConnectionPoint FindPin(string label) => points.TryGetValue(label, out var point)
            ? point
            : throw new AiBridgeException($"The part has no pin '{label}'.");

        var elementPins = new HashSet<string>();
        foreach (var element in definition.Elements)
        {
            foreach (var label in element.Pins)
            {
                FindPin(label);
                if (!elementPins.Add(label))
                {
                    throw new AiBridgeException($"The pin '{label}' belongs to more than one element.");
                }
            }
            var pair = CreateElement(element, FindPin);
            pair.ShowValue = element.ShowValue;
            var defaultPosition = pair.GetDefaultValuePosition();
            pair.ValuePosition = new Point(element.ValueX ?? defaultPosition.X, element.ValueY ?? defaultPosition.Y);
            // The points were already added; AddPair would add them again.
            part.ConnectionPairs.Add(pair);
        }

        if (definition.StateGroups.Count > 0)
        {
            part.StateGroups = definition.StateGroups.Select(group => new PartStateGroup
            {
                Label = string.IsNullOrWhiteSpace(group.Label) ? "State" : group.Label,
                States = group.States.Select(state => new PartState
                {
                    Label = state.Label,
                    ConnectionGroups = state.Connections.Select(connection => connection.Count >= 2
                        ? new ConnectionGroup { ConnectedPints = connection.Distinct().Select(FindPin).ToList() }
                        : throw new AiBridgeException($"A connection in state '{state.Label}' needs at least two pins."))
                        .ToList()
                }).ToList()
            }).ToList();
            part.ResetStates();
        }

        return part;
    }

    /// <summary>
    /// export_part: the file name and JSON content of a catalog part.
    /// </summary>
    private Task<object> ExportPartAsync(int catalogIndex)
    {
        var part = FindCatalogPart(catalogIndex).Part;
        return ExportAsync(part, part.Name, "part");
    }

    /// <summary>
    /// set_part_svg: replaces the artwork of a catalog part and saves it like update_part; the rest of the part stays.
    /// </summary>
    private Task<object> SetPartSvgAsync(int catalogIndex, string svgMarkup, bool overwrite)
    {
        var existing = FindCatalogPart(catalogIndex);
        var part = existing.Part.Clone();
        part.SvgMarkup = svgMarkup;
        return SavePartAsync(part, existing, overwrite);
    }

    /// <summary>
    /// delete_local_part: deletes a part saved locally. When it is open in the part editor, it stays there unsaved.
    /// </summary>
    /// <exception cref="AiBridgeException">The part is from the repository.</exception>
    private async Task<object> DeleteLocalPartAsync(int catalogIndex)
    {
        var info = FindCatalogPart(catalogIndex);
        if (!info.IsLocal)
        {
            throw new AiBridgeException("The part is from the repository. Only parts saved locally can be deleted.");
        }

        await PartsService.DeleteLocalPartAsync(info.File);
        if (editorState.PartEditor.Source is { IsLocal: true } source && source.File == info.File)
        {
            editorState.PartEditor.Source = null;
        }
        return new { deleted = info.File };
    }

    /// <summary>
    /// import_part: reads part JSON like the part editor's import and saves it like "Save locally". Returns its catalogIndex.
    /// </summary>
    /// <exception cref="InvalidDataException">The JSON is not a valid part.</exception>
    private async Task<object> ImportPartAsync(string content, bool overwrite)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        return await SavePartAsync(await ObjectJsonSerializer.ImportAsync<CircuitPart>(stream), null, overwrite);
    }

    /// <summary>
    /// Describes a part: pins, elements, and state groups with the pins each state connects.
    /// </summary>
    private static object DescribePart(CircuitPart part, bool fromRepository, int catalogIndex) => new
    {
        catalogIndex,
        name = part.Name,
        description = part.Description,
        tags = part.Tags,
        fromRepository,
        width = part.Width,
        height = part.Height,
        customTextValue = part.CustomTextValue,
        pins = part.Points.Select((point, index) => new
        {
            index,
            label = point.Label,
            x = point.LocalPosition.X,
            y = point.LocalPosition.Y
        }),
        elements = part.ConnectionPairs.Select(DescribeElement),
        stateGroups = part.StateGroups.Select(group => new
        {
            label = group.Label,
            states = group.States.Select(state => new
            {
                label = state.Label,
                connections = state.ConnectionGroups.Select(connection => connection.ConnectedPints.Select(PinName))
            })
        })
    };

    /// <summary>
    /// Describes one element (coil, resistor, capacitor, output, potentiometer) with its pins and values.
    /// </summary>
    private static object DescribeElement(ConnectionPair pair) => pair switch
    {
        CoilPair coil => new
        {
            type = "coil", name = coil.Name, pins = coil.GetPoints().Select(PinName), resistance = (double?)coil.Resistance,
            inductance = (double?)coil.Inductance, color = coil.Color, winding = coil.Winding.ToString(),
            polarity = coil.Polarity.ToString(), value = DescribeValue(coil)
        },
        ResistorPair resistor => new { type = "resistor", name = resistor.Name, pins = resistor.GetPoints().Select(PinName), resistance = resistor.Resistance, value = DescribeValue(resistor) },
        CapacitorPair capacitor => new { type = "capacitor", name = capacitor.Name, pins = capacitor.GetPoints().Select(PinName), capacitance = capacitor.Capacitance, value = DescribeValue(capacitor) },
        OutputPair output => new { type = "output", name = output.Name, pins = output.GetPoints().Select(PinName), inputImpedance = output.InputImpedance, value = DescribeValue(output) },
        Potentiometer potentiometer => new
        {
            type = potentiometer is BalancePotentiometer ? "balancePotentiometer" : "potentiometer", name = potentiometer.Name, pins = potentiometer.GetPoints().Select(PinName),
            resistance = potentiometer.Resistance, position = potentiometer.Position, value = DescribeValue(potentiometer)
        },
        _ => new { type = pair.TypeName.ToLowerInvariant(), name = pair.Name, pins = pair.GetPoints().Select(PinName) }
    };

    /// <summary>
    /// The value text of an element and the center where it is shown, or null when it is hidden.
    /// </summary>
    private static object? DescribeValue(ConnectionPair pair) =>
        pair.ShowValue ? new { text = pair.GetValueText(), x = pair.ValuePosition.X, y = pair.ValuePosition.Y } : null;

    /// <summary>
    /// Creates an element of create_part from its definition; missing values get defaults.
    /// </summary>
    /// <exception cref="AiBridgeException">The type, pin count, or a required value is invalid.</exception>
    private static ConnectionPair CreateElement(AiElementDefinition element, Func<string, ConnectionPoint> getPin)
    {
        var type = element.Type.Trim().ToLowerInvariant();
        var expectedPins = type switch { "potentiometer" => 3, "balancepotentiometer" => 6, _ => 2 };
        if (element.Pins.Count != expectedPins)
        {
            throw new AiBridgeException($"A {type} element needs {expectedPins} pins.");
        }

        var first = getPin(element.Pins[0]);
        var second = getPin(element.Pins[1]);
        return type switch
        {
            "coil" => new CoilPair
            {
                Name = element.Name,
                Point1 = first,
                Point2 = second,
                Resistance = element.Resistance ?? 6_000,
                Inductance = element.Inductance ?? 2.5,
                Color = element.Color is null ? "#e63946" : ValidateColor(element.Color),
                Winding = ParseEnum(element.Winding, CoilWindingDirection.CCW),
                Polarity = ParseEnum(element.Polarity, CoilPolarity.North)
            },
            "resistor" => new ResistorPair
            {
                Name = element.Name,
                Point1 = first,
                Point2 = second,
                Resistance = element.Resistance ?? throw new AiBridgeException("A resistor needs a resistance.")
            },
            "capacitor" => new CapacitorPair
            {
                Name = element.Name,
                Point1 = first,
                Point2 = second,
                Capacitance = element.Capacitance ?? throw new AiBridgeException("A capacitor needs a capacitance.")
            },
            "output" => new OutputPair
            {
                Name = element.Name,
                Point1 = first,
                Point2 = second,
                InputImpedance = element.InputImpedance ?? 1_000_000
            },
            "potentiometer" => CreatePotentiometer(element, new Potentiometer { A = first, W = second, B = getPin(element.Pins[2]) }),
            "balancepotentiometer" => CreatePotentiometer(element, new BalancePotentiometer
            {
                A = first,
                W = second,
                B = getPin(element.Pins[2]),
                A2 = getPin(element.Pins[3]),
                W2 = getPin(element.Pins[4]),
                B2 = getPin(element.Pins[5])
            }),
            _ => throw new AiBridgeException($"Unknown element type '{element.Type}'.")
        };
    }

    /// <summary>
    /// Fills the values of a new potentiometer or balance potentiometer that already has its pins.
    /// </summary>
    /// <exception cref="AiBridgeException">The name or resistance is invalid.</exception>
    private static Potentiometer CreatePotentiometer(AiElementDefinition element, Potentiometer potentiometer)
    {
        potentiometer.Name = element.Name;
        potentiometer.Resistance = element.Resistance ?? 0;
        if (!potentiometer.IsValid)
        {
            throw new AiBridgeException("A potentiometer needs a name and a positive resistance.");
        }
        potentiometer.Position = ValidatePosition(element.Position ?? potentiometer.Position);
        return potentiometer;
    }

    /// <summary>
    /// Parses an enum value case-insensitively; null gives the default.
    /// </summary>
    /// <exception cref="AiBridgeException">The value is not one of the enum names.</exception>
    private static TEnum ParseEnum<TEnum>(string? value, TEnum defaultValue) where TEnum : struct, Enum =>
        value is null
            ? defaultValue
            : Enum.TryParse<TEnum>(value, true, out var parsed)
                ? parsed
                : throw new AiBridgeException($"'{value}' is not one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");
}
