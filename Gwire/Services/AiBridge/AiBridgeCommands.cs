using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using Gwire.Pages;
using Gwire.Serialization;
using Gwire.UndoRedo;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Gwire.Services;

/// <summary>
/// Executes the AI bridge tools on the app's own state: the parts catalog in <see cref="GwirePartsService"/> and the
/// scheme in <see cref="EditorStateService.SchemeEditor"/>. Scheme changes are applied with the existing undoable actions
/// and recorded in the scheme editor history, so the user can undo them and the page re-renders through
/// <see cref="UndoRedoService.UndoRedoHistoryWrapper.Changed"/>.
/// Scheme elements are addressed by their index in <see cref="Circuit.Parts"/> (as get_scheme returns it), because
/// copies of the same catalog part share one <see cref="CircuitPart.Id"/>. Pins are addressed by label, or by
/// "#index" in the part's points when the label is empty or not unique.
/// Catalog parts are addressed by their index in <see cref="GwirePartsService.Parts"/> (as the Add part dialog picks
/// the object), because catalog files can share an Id (see todo.md).
/// </summary>
public partial class AiBridgeCommands(EditorStateService editorState, UndoRedoService undoRedo, GwirePartsService parts,
    ConfirmationService confirmation)
{
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// The scheme editor's context over the same state and history the page uses; created here because the page may
    /// not be open. It has no page to re-render; <see cref="AiBridgeService.CommandExecuted"/> does that.
    /// </summary>
    private CascadingSchemeEditorContext Scheme => scheme ??= new CascadingSchemeEditorContext(editorState.SchemeEditor,
        undoRedo.getHistory(HistoryIds.SchemeEditor), parts.CreatePartSearchOptions("Add part"), EventCallback.Empty);

    private Circuit Circuit => editorState.SchemeEditor.Circuit;

    private CascadingSchemeEditorContext? scheme;

    /// <summary>
    /// Executes one tool with its JSON arguments and returns the result to serialize.
    /// </summary>
    /// <exception cref="AiBridgeException">The arguments are invalid or the command cannot be done now.</exception>
    public async Task<object?> ExecuteAsync(string tool, JsonElement args) => tool switch
    {
        "list_tags" => parts.Tags,
        "search_parts" => SearchParts(OptionalString(args, "text"), OptionalStrings(args, "tags")),
        "get_part" => DescribePart(FindCatalogPart(RequiredInt(args, "catalogIndex")), RequiredInt(args, "catalogIndex")),
        "create_part" => CreatePart(args.GetProperty("definition").Deserialize<AiPartDefinition>(JsonOptions)
            ?? throw new AiBridgeException("Missing argument 'definition'.")),
        "export_part" => await ExportAsync(FindCatalogPart(RequiredInt(args, "catalogIndex"))),
        "get_scheme" => DescribeScheme(),
        "new_scheme" => await NewSchemeAsync(OptionalString(args, "name"), OptionalString(args, "description"),
            OptionalStrings(args, "tags")),
        "set_scheme_details" => await SetSchemeDetailsAsync(OptionalString(args, "name"), OptionalString(args, "description"),
            OptionalStrings(args, "tags")),
        "add_part" => AddPart(RequiredInt(args, "catalogIndex"), RequiredFloat(args, "x"), RequiredFloat(args, "y")),
        "move_part" => MovePart(RequiredInt(args, "index"), RequiredFloat(args, "x"), RequiredFloat(args, "y")),
        "remove_part" => RemoveElement(GetCircuitPart(RequiredInt(args, "index"))),
        "remove_cable" => RemoveElement(GetCable(RequiredInt(args, "index"))),
        "connect" => Connect(RequiredInt(args, "fromIndex"), RequiredString(args, "fromPin"),
            RequiredInt(args, "toIndex"), RequiredString(args, "toPin"), OptionalString(args, "color")),
        "set_part_state" => SetPartState(RequiredInt(args, "index"), OptionalString(args, "stateGroup"),
            RequiredString(args, "state")),
        "set_pot_position" => SetPotentiometerPosition(RequiredInt(args, "index"), OptionalString(args, "potentiometer"),
            RequiredInt(args, "position")),
        "set_part_value" => SetPartValue(RequiredInt(args, "index"), OptionalString(args, "value") ?? string.Empty),
        "export_scheme" => await ExportAsync(Circuit),
        "trace_path" => TracePath(RequiredInt(args, "fromIndex"), RequiredString(args, "fromPin"),
            RequiredInt(args, "toIndex"), RequiredString(args, "toPin")),
        "get_signal" => GetSignal(),
        "get_point_signal" => GetPointSignal(RequiredInt(args, "index"), RequiredString(args, "pin")),
        "check_scheme" => CheckScheme(),
        _ => throw new AiBridgeException($"Unknown tool '{tool}'.")
    };

    #region catalog

    private object SearchParts(string? text, List<string>? tags)
    {
        var terms = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Parts.Select((part, catalogIndex) => (part, catalogIndex))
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

    private CircuitPart FindCatalogPart(int catalogIndex) => catalogIndex >= 0 && catalogIndex < parts.Parts.Count
        ? parts.Parts[catalogIndex]
        : throw new AiBridgeException($"No catalog part has the index {catalogIndex}. Use search_parts.");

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

    private static object DescribeElement(ConnectionPair pair) => pair switch
    {
        CoilPair coil => new
        {
            type = "coil", name = coil.Name, pins = coil.GetPoints().Select(PinName), resistance = (double?)coil.Resistance,
            inductance = (double?)coil.Inductance, color = coil.Color, winding = coil.Winding.ToString(),
            polarity = coil.Polarity.ToString()
        },
        ResistorPair resistor => new { type = "resistor", name = resistor.Name, pins = resistor.GetPoints().Select(PinName), resistance = resistor.Resistance },
        CapacitorPair capacitor => new { type = "capacitor", name = capacitor.Name, pins = capacitor.GetPoints().Select(PinName), capacitance = capacitor.Capacitance },
        OutputPair output => new { type = "output", name = output.Name, pins = output.GetPoints().Select(PinName), inputImpedance = output.InputImpedance },
        Potentiometer potentiometer => new
        {
            type = "potentiometer", name = potentiometer.Name, pins = potentiometer.GetPoints().Select(PinName),
            resistance = potentiometer.Resistance, position = potentiometer.Position
        },
        _ => new { type = pair.TypeName.ToLowerInvariant(), name = pair.Name, pins = pair.GetPoints().Select(PinName) }
    };

    /// <summary>
    /// Builds the part and saves it to the catalog with <see cref="GwirePartsService.SavePart"/> (in memory, like
    /// "Save locally" in the part editor), so add_part can use it at once.
    /// </summary>
    private object CreatePart(AiPartDefinition definition)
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
            // The points were already added; AddPair would add them again.
            part.ConnectionPairs.Add(CreateElement(element, FindPin));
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

        parts.SavePart(part);
        return new { catalogIndex = parts.Parts.FindIndex(p => p.Id == part.Id) };
    }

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

    private static TEnum ParseEnum<TEnum>(string? value, TEnum defaultValue) where TEnum : struct, Enum =>
        value is null
            ? defaultValue
            : Enum.TryParse<TEnum>(value, true, out var parsed)
                ? parsed
                : throw new AiBridgeException($"'{value}' is not one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");

    private static async Task<string> ExportAsync<T>(T value)
    {
        await using var stream = new MemoryStream();
        await ObjectJsonSerializer.ExportAsync(value, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    #endregion

    #region scheme

    private object DescribeScheme() => new
    {
        name = Circuit.Name,
        description = Circuit.Description,
        tags = Circuit.Tags,
        parts = Circuit.Parts.Select((element, index) => (element, index))
            .Where(entry => entry.element is CircuitPart)
            .Select(entry => (part: (CircuitPart)entry.element, entry.index))
            .Select(entry => new
            {
                entry.index,
                name = entry.part.Name,
                center = GetCenter(entry.part),
                value = entry.part.CustomTextValue,
                stateGroups = entry.part.StateGroups.Where(group => group.States.Count > 0).Select(group => new
                {
                    label = group.Label,
                    states = group.States.Select(state => state.Label),
                    active = group.ActiveState?.Label
                }),
                potentiometers = entry.part.ConnectionPairs.OfType<Potentiometer>()
                    .Select(potentiometer => new { name = potentiometer.Name, potentiometer.Position }),
                pins = entry.part.Points.Select(point => new
                {
                    pin = PinName(point),
                    connectedTo = point.ConnectionPoints.Select(DescribePin)
                })
            }),
        cables = Circuit.Parts.Select((element, index) => (element, index))
            .Where(entry => entry.element is CablePart)
            .Select(entry => new
            {
                entry.index,
                name = entry.element.Name,
                color = ((CablePart)entry.element).Color,
                ends = entry.element.Points.Select(point => point.ConnectionPoints.Select(DescribePin))
            })
    };

    private async Task<object> NewSchemeAsync(string? name, string? description, List<string>? tags)
    {
        ValidateTags(tags);
        EnsureNotFrozen();
        if (Scheme.HasUnsavedChanges && await confirmation.ShowAsync("Unsaved changes",
                "The AI wants to start a new scheme. This scheme has unsaved changes. Do you want to discard them?")
            != ConfirmationResult.YES)
        {
            throw new AiBridgeException("The user kept the current scheme, which has unsaved changes.");
        }

        EnsureNotFrozen();
        await Scheme.SetCircuit(new Circuit
        {
            Name = name ?? string.Empty,
            Description = description ?? string.Empty,
            Tags = tags ?? []
        }, null);
        return new { };
    }

    /// <summary>Like the details panel, not recorded in the history.</summary>
    private async Task<object> SetSchemeDetailsAsync(string? name, string? description, List<string>? tags)
    {
        ValidateTags(tags);
        EnsureNotFrozen();
        await Scheme.ChangeState(state =>
        {
            state.Circuit.Name = name ?? state.Circuit.Name;
            state.Circuit.Description = description ?? state.Circuit.Description;
            state.Circuit.Tags = tags ?? state.Circuit.Tags;
        });
        return new { };
    }

    private object AddPart(int catalogIndex, float x, float y)
    {
        var catalogPart = FindCatalogPart(catalogIndex);
        Execute(AddPartAction.CreatePart(Circuit, editorState.SchemeEditor, catalogPart, new Point(x, y)));
        return new { index = Circuit.Parts.Count - 1 };
    }

    private object MovePart(int index, float x, float y)
    {
        var part = GetCircuitPart(index);
        var after = new Point(x - part.SvgLocalPosition.X - part.Width / 2f, y - part.SvgLocalPosition.Y - part.Height / 2f);
        Execute(new MovePartAction(part, part.SchemePosition.Copy(), after));
        return new { };
    }

    private object RemoveElement(BaseCircuitPart element)
    {
        Execute(new RemovePartAction(Circuit, editorState.SchemeEditor, element));
        return new { };
    }

    /// <summary>
    /// Adds a cable and connects its ends to the two pins, as if the user added a cable and dragged both ends: up to
    /// four history entries (add, two ends, color).
    /// </summary>
    private object Connect(int fromIndex, string fromPin, int toIndex, string toPin, string? color)
    {
        var from = GetPin(GetCircuitPart(fromIndex), fromPin);
        var to = GetPin(GetCircuitPart(toIndex), toPin);
        if (ReferenceEquals(from, to))
        {
            throw new AiBridgeException("A cable needs two different pins.");
        }
        if (color is not null)
        {
            ValidateColor(color);
        }
        EnsureNotFrozen();

        var start = GetSchemePosition(from);
        var end = GetSchemePosition(to);
        Execute(AddPartAction.CreateCable(Circuit, editorState.SchemeEditor, new Point((start.X + end.X) / 2, (start.Y + end.Y) / 2)));
        var cable = (CablePart)Circuit.Parts[^1];
        ConnectCableEnd(cable.Points[0], from);
        ConnectCableEnd(cable.Points[1], to);
        if (color is not null)
        {
            Execute(new ChangeCableColorAction(cable, cable.Color, color));
        }
        return new { index = Circuit.Parts.Count - 1 };
    }

    /// <summary>Connects a cable end like dropping it on a pin: the change is applied, then recorded.</summary>
    private void ConnectCableEnd(ConnectionPoint end, ConnectionPoint pin)
    {
        var before = end.LocalPosition.Copy();
        var beforeConnections = end.ConnectionPoints.ToArray();
        end.Connect(pin);
        Scheme.History.addRedoAction(new MoveCablePointAction(end, before, beforeConnections));
    }

    private object SetPartState(int index, string? stateGroup, string state)
    {
        var part = GetCircuitPart(index);
        var groups = part.StateGroups.Where(group => group.States.Count > 0).ToList();
        var group = stateGroup is null
            ? groups.Count == 1 ? groups[0] : throw new AiBridgeException("The part has more than one state group; name the stateGroup.")
            : groups.FirstOrDefault(candidate => candidate.Label == stateGroup)
                ?? throw new AiBridgeException($"The part has no state group '{stateGroup}'.");
        var after = group.States.FirstOrDefault(candidate => candidate.Label == state)
            ?? throw new AiBridgeException($"The state group '{group.Label}' has no state '{state}'.");
        Execute(new ChangePartStateAction(part, group, after));
        return new { };
    }

    private object SetPotentiometerPosition(int index, string? name, int position)
    {
        var part = GetCircuitPart(index);
        var potentiometers = part.ConnectionPairs.OfType<Potentiometer>().ToList();
        var potentiometer = name is null
            ? potentiometers.Count == 1 ? potentiometers[0] : throw new AiBridgeException("Name the potentiometer; the part has none or more than one.")
            : potentiometers.FirstOrDefault(candidate => candidate.Name == name)
                ?? throw new AiBridgeException($"The part has no potentiometer '{name}'.");
        Execute(new ChangePotentiometerPositionAction(part, potentiometer, ValidatePosition(position)));
        return new { };
    }

    private object SetPartValue(int index, string value)
    {
        Execute(new ChangePartValueAction(GetCircuitPart(index), value));
        return new { };
    }

    #endregion

    #region testing

    private object TracePath(int fromIndex, string fromPin, int toIndex, string toPin)
    {
        var path = GetPin(GetElement(fromIndex), fromPin).FindPathTo(GetPin(GetElement(toIndex), toPin));
        return new { connected = path.Count > 0, path = path.Select(DescribePin) };
    }

    private object GetSignal()
    {
        var trace = CircuitSignalTracer.TraceWithPoints(Circuit);
        var circuitParts = Circuit.Parts.Select((element, index) => (element, index))
            .Where(entry => entry.element is CircuitPart)
            .Select(entry => (part: (CircuitPart)entry.element, entry.index))
            .ToList();
        return new
        {
            note = "Illustrative levels in dB relative to each coil's own signal, not an electrical simulation.",
            coils = circuitParts.SelectMany(entry => entry.part.ConnectionPairs.OfType<CoilPair>().Select(coil => new
            {
                entry.index,
                part = entry.part.Name,
                coil = coil.Name,
                heard = trace.PointSignals.Values.Any(signals => signals.ContainsKey(coil))
            })),
            outputs = circuitParts.SelectMany(entry => entry.part.ConnectionPairs.OfType<OutputPair>().Select(output => new
            {
                entry.index,
                part = entry.part.Name,
                output = output.Name,
                pin = PinName(output.Point1),
                signal = DescribeSpotSignal(trace, output.Point1)
            }))
        };
    }

    private object GetPointSignal(int index, string pin)
    {
        var point = GetPin(GetElement(index), pin);
        return new
        {
            note = "Illustrative levels in dB relative to each coil's own signal, not an electrical simulation.",
            signal = DescribeSpotSignal(CircuitSignalTracer.TraceWithPoints(Circuit), point)
        };
    }

    /// <summary>
    /// The coil signals at a spot (the point and the points connected to it, one node in the calculation), as the point
    /// signal popup shows them; the combined signal sums only levels.
    /// </summary>
    private object DescribeSpotSignal(SignalTraceResult trace, ConnectionPoint point)
    {
        var signals = point.ConnectionPoints.Prepend(point)
            .Select(spotPoint => trace.PointSignals.GetValueOrDefault(spotPoint))
            .FirstOrDefault(found => found is not null);
        if (signals is null)
        {
            return new { reached = false };
        }

        var levels = signals.Values.Where(signal => signal.Role == SignalRole.Level).Select(signal => signal.Spectrum).ToList();
        return new
        {
            reached = true,
            combined = levels.Count == 0 ? null : DescribeSpectrum(levels.Aggregate(default(SignalSpectrum), (total, level) => total.Combine(level))),
            coils = signals.Select(entry => new
            {
                index = Circuit.Parts.FindIndex(element => element is CircuitPart part && part.ConnectionPairs.Contains(entry.Key)),
                coil = entry.Key.Name,
                role = entry.Value.Role.ToString(),
                spectrum = DescribeSpectrum(entry.Value.Spectrum)
            })
        };
    }

    private static object DescribeSpectrum(SignalSpectrum spectrum) => new
    {
        bassDb = Math.Round(SignalSpectrum.ToDecibels(spectrum.Bass), 1),
        midsDb = Math.Round(SignalSpectrum.ToDecibels(spectrum.Mids), 1),
        trebleDb = Math.Round(SignalSpectrum.ToDecibels(spectrum.Treble), 1)
    };

    private object CheckScheme() => new
    {
        unconnectedCableEnds = Circuit.Parts.OfType<CablePart>()
            .SelectMany(cable => cable.Points.Where(point => point.ConnectionPoints.Count == 0))
            .Select(DescribePin),
        unconnectedPins = Circuit.Parts.OfType<CircuitPart>()
            .SelectMany(part => part.Points.Where(point => point.ConnectionPoints.Count == 0))
            .Select(DescribePin)
    };

    #endregion

    #region helpers

    private void Execute(IUndoableAction action)
    {
        if (!Scheme.ExecuteAction(action))
        {
            throw BusyException();
        }
    }

    private void EnsureNotFrozen()
    {
        if (Scheme.History.IsFrozen)
        {
            throw BusyException();
        }
    }

    private static AiBridgeException BusyException() =>
        new("The scheme editor is busy (the user is dragging, exporting, or loading). Try again.");

    private BaseCircuitPart GetElement(int index) => index >= 0 && index < Circuit.Parts.Count
        ? Circuit.Parts[index]
        : throw new AiBridgeException($"The scheme has no element with index {index}. Use get_scheme.");

    private CircuitPart GetCircuitPart(int index) => GetElement(index) as CircuitPart
        ?? throw new AiBridgeException($"The element {index} is a cable, not a part.");

    private CablePart GetCable(int index) => GetElement(index) as CablePart
        ?? throw new AiBridgeException($"The element {index} is a part, not a cable.");

    private static ConnectionPoint GetPin(BaseCircuitPart element, string pin)
    {
        if (pin.StartsWith('#') && int.TryParse(pin.AsSpan(1), out var pinIndex))
        {
            return pinIndex >= 0 && pinIndex < element.Points.Count
                ? element.Points[pinIndex]
                : throw new AiBridgeException($"'{element.Name}' has no pin {pin}.");
        }

        var matches = element.Points.Where(point => point.Label == pin).ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new AiBridgeException($"'{element.Name}' has no pin '{pin}'. Pins: {string.Join(", ", element.Points.Select(PinName))}."),
            _ => throw new AiBridgeException($"'{element.Name}' has more than one pin '{pin}'; use \"#index\".")
        };
    }

    private static string PinName(ConnectionPoint point)
    {
        var index = point.Owner.Points.IndexOf(point);
        return string.IsNullOrEmpty(point.Label) || point.Owner.Points.Count(other => other.Label == point.Label) > 1
            ? $"#{index}"
            : point.Label;
    }

    private object DescribePin(ConnectionPoint point) => new
    {
        index = Circuit.Parts.IndexOf(point.Owner),
        element = point.Owner.Name,
        pin = PinName(point)
    };

    private static object GetCenter(CircuitPart part) => new
    {
        x = part.SchemePosition.X + part.SvgLocalPosition.X + part.Width / 2f,
        y = part.SchemePosition.Y + part.SvgLocalPosition.Y + part.Height / 2f
    };

    private static Point GetSchemePosition(ConnectionPoint point) => point.Owner is CircuitPart part
        ? new Point(part.SchemePosition.X + point.LocalPosition.X, part.SchemePosition.Y + point.LocalPosition.Y)
        : point.LocalPosition.Copy();

    private void ValidateTags(List<string>? tags)
    {
        if (tags?.FirstOrDefault(tag => !parts.Tags.Contains(tag)) is { } unknown)
        {
            throw new AiBridgeException($"Unknown tag '{unknown}'. Use list_tags.");
        }
    }

    private static int ValidatePosition(int position) => Potentiometer.Positions.Contains(position)
        ? position
        : throw new AiBridgeException("A potentiometer position must be 0, 25, 50, 75, or 100.");

    private static string ValidateColor(string color) => ColorPattern().IsMatch(color)
        ? color
        : throw new AiBridgeException($"'{color}' is not a #rrggbb color.");

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorPattern();

    private static JsonElement? GetArgument(JsonElement args, string name) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value
            : null;

    private static string? OptionalString(JsonElement args, string name) => GetArgument(args, name)?.GetString();

    private static string RequiredString(JsonElement args, string name) =>
        OptionalString(args, name) ?? throw new AiBridgeException($"Missing argument '{name}'.");

    private static List<string>? OptionalStrings(JsonElement args, string name) =>
        GetArgument(args, name)?.Deserialize<List<string>>(JsonOptions);

    private static int RequiredInt(JsonElement args, string name) =>
        GetArgument(args, name) is { } value && value.TryGetInt32(out var number)
            ? number
            : throw new AiBridgeException($"Missing or invalid integer argument '{name}'.");

    private static float RequiredFloat(JsonElement args, string name) =>
        GetArgument(args, name) is { } value && value.TryGetSingle(out var number)
            ? number
            : throw new AiBridgeException($"Missing or invalid number argument '{name}'.");

    #endregion
}
