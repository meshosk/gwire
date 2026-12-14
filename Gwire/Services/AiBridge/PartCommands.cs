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
/// update_part, export_part, import_part (repo_load_part on the MCP server), and set_part_svg.
/// </summary>
public class PartCommands : AiCommandsBase
{
    /// <summary>
    /// Registers the catalog tools.
    /// </summary>
    public PartCommands(GwirePartsService parts) : base(parts)
    {
        Command("search_parts", args => SearchParts(OptionalString(args, "text"), OptionalStrings(args, "tags")));
        Command("get_part", args => GetPart(RequiredInt(args, "catalogIndex")));
        Command("create_part", args => CreatePart(args.GetProperty("definition").Deserialize<AiPartDefinition>(JsonOptions)
            ?? throw new AiBridgeException("Missing argument 'definition'.")));
        Command("update_part", args => UpdatePart(RequiredInt(args, "catalogIndex"),
            args.GetProperty("definition").Deserialize<AiPartDefinition>(JsonOptions)
            ?? throw new AiBridgeException("Missing argument 'definition'.")));
        AsyncCommand("export_part", args => ExportPartAsync(RequiredInt(args, "catalogIndex")));
        AsyncCommand("import_part", args => ImportPartAsync(RequiredString(args, "content")));
        Command("set_part_svg", args => SetPartSvg(RequiredInt(args, "catalogIndex"), RequiredString(args, "svgMarkup")));
    }

    /// <summary>
    /// search_parts: catalog parts whose name or description contains all words of the text and that have all the tags,
    /// sorted by name.
    /// </summary>
    private object SearchParts(string? text, List<string>? tags)
    {
        var terms = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return PartsService.Parts.Select((part, catalogIndex) => (part, catalogIndex))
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
                fromRepository = entry.part.IsFromRepo,
                pins = entry.part.Points.Select(PinName)
            })
            .ToList();
    }

    /// <summary>
    /// get_part: the full definition of a catalog part.
    /// </summary>
    private object GetPart(int catalogIndex) => DescribePart(FindCatalogPart(catalogIndex), catalogIndex);

    /// <summary>
    /// Builds the part and saves it to the catalog with <see cref="GwirePartsService.SavePart"/> (in memory, like
    /// "Save locally" in the part editor), so add_part can use it at once.
    /// </summary>
    private object CreatePart(AiPartDefinition definition)
    {
        var part = BuildPart(definition);
        PartsService.SavePart(part);
        return new { catalogIndex = PartsService.Parts.FindIndex(p => p.Id == part.Id) };
    }

    /// <summary>
    /// update_part: replaces a catalog part with a part built from the definition and saves it like "Save locally". The
    /// part keeps its Id, and without new artwork (svgMarkup) also its artwork, position, and rotation.
    /// </summary>
    private object UpdatePart(int catalogIndex, AiPartDefinition definition)
    {
        var existing = FindCatalogPart(catalogIndex);
        var part = BuildPart(definition);
        part.Id = existing.Id;
        if (string.IsNullOrEmpty(definition.SvgMarkup))
        {
            part.SvgMarkup = existing.SvgMarkup;
            part.SvgLocalPosition = existing.SvgLocalPosition;
            part.SvgRotation = existing.SvgRotation;
        }
        PartsService.SavePart(part);
        return new { catalogIndex = PartsService.Parts.FindIndex(p => p.Id == part.Id) };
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
        var part = FindCatalogPart(catalogIndex);
        return ExportAsync(part, part.Name, "part");
    }

    /// <summary>
    /// set_part_svg: replaces the artwork of a catalog part and saves it like "Save locally"; the rest of the part stays.
    /// </summary>
    private object SetPartSvg(int catalogIndex, string svgMarkup)
    {
        var part = FindCatalogPart(catalogIndex).Clone();
        part.SvgMarkup = svgMarkup;
        PartsService.SavePart(part);
        return new { };
    }

    /// <summary>
    /// import_part: reads part JSON like the part editor's import and saves it to the catalog like "Save locally", so it
    /// replaces a part with the same Id. Returns its catalogIndex.
    /// </summary>
    /// <exception cref="InvalidDataException">The JSON is not a valid part.</exception>
    private async Task<object> ImportPartAsync(string content)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var part = await ObjectJsonSerializer.ImportAsync<CircuitPart>(stream);
        PartsService.SavePart(part);
        return new { catalogIndex = PartsService.Parts.FindIndex(saved => saved.Id == part.Id) };
    }

    /// <summary>
    /// Describes a part: pins, elements, and state groups with the pins each state connects.
    /// </summary>
    private static object DescribePart(CircuitPart part, int catalogIndex) => new
    {
        catalogIndex,
        name = part.Name,
        description = part.Description,
        tags = part.Tags,
        fromRepository = part.IsFromRepo,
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
            type = "potentiometer", name = potentiometer.Name, pins = potentiometer.GetPoints().Select(PinName),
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
        var expectedPins = type == "potentiometer" ? 3 : 2;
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
            "potentiometer" => CreatePotentiometer(element, first, second, getPin(element.Pins[2])),
            _ => throw new AiBridgeException($"Unknown element type '{element.Type}'.")
        };
    }

    /// <summary>
    /// Creates a potentiometer element on the pins A, wiper, and B.
    /// </summary>
    /// <exception cref="AiBridgeException">The name or resistance is invalid.</exception>
    private static Potentiometer CreatePotentiometer(AiElementDefinition element, ConnectionPoint a, ConnectionPoint w, ConnectionPoint b)
    {
        var potentiometer = new Potentiometer { Name = element.Name, Resistance = element.Resistance ?? 0, A = a, W = w, B = b };
        if (!potentiometer.IsValid)
        {
            throw new AiBridgeException("A potentiometer needs a name and a positive resistance.");
        }
        potentiometer.Position = ValidatePosition(element.Position ?? 100);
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
