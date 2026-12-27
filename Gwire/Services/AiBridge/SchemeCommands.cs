using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Models.Signal;
using Gwire.Pages;
using Gwire.Services.AiBridge.Models;
using Gwire.UndoRedo;
using Gwire.UndoRedo.Actions;
using Gwire.Serialization;
using Microsoft.AspNetCore.Components;
using System.Text;
using System.Text.Json;

namespace Gwire.Services.AiBridge;

/// <summary>
/// AI bridge commands for the scheme in <see cref="EditorStateService.SchemeEditor"/>: building it and testing it.
/// Scheme changes are applied with the existing undoable actions and recorded in the scheme editor history, so the user
/// can undo them and the page re-renders through <see cref="UndoRedoService.UndoRedoHistoryWrapper.Changed"/>.
/// Scheme elements are addressed by their index in <see cref="Circuit.Parts"/> (as get_scheme returns it), because
/// copies of the same catalog part share one <see cref="CircuitPart.Id"/>. Pins are addressed by label, or by
/// "#index" in the part's points when the label is empty or not unique.
/// </summary>
public class SchemeCommands : AiCommandsBase
{
    /// <summary>
    /// Whether a confirmation shown by new_scheme or import_scheme waits for an answer.
    /// </summary>
    public bool IsConfirmationPending => schemeReplacement is { IsCompleted: false };

    /// <summary>
    /// Raised when the scheme was replaced after a confirmation, which can be outside a command (the user clicked).
    /// </summary>
    public event Action? SchemeReplaced;

    /// <summary>
    /// The scheme editor's context over the same state and history the page uses; created here because the page may
    /// not be open. It has no page to re-render; <see cref="AiBridgeService.CommandExecuted"/> does that.
    /// </summary>
    private CascadingSchemeEditorContext Scheme => scheme ??= new CascadingSchemeEditorContext(editorState.SchemeEditor,
        undoRedo.getHistory(HistoryIds.SchemeEditor), PartsService.CreatePartSearchOptions("Add part"), PartsService, EventCallback.Empty);

    private Circuit Circuit => editorState.SchemeEditor.Circuit;

    private readonly EditorStateService editorState;

    private readonly UndoRedoService undoRedo;

    private readonly ConfirmationService confirmation;

    private CascadingSchemeEditorContext? scheme;

    /// <summary>
    /// The last replacement that needed a confirmation, until answer_confirmation returns its answer.
    /// </summary>
    private Task<ConfirmationResult>? schemeReplacement;

    /// <summary>
    /// Registers the scheme and testing tools.
    /// </summary>
    public SchemeCommands(EditorStateService editorState, UndoRedoService undoRedo, GwirePartsService parts,
        ConfirmationService confirmation) : base(parts)
    {
        this.editorState = editorState;
        this.undoRedo = undoRedo;
        this.confirmation = confirmation;
        Command("get_scheme", _ => DescribeScheme());
        AsyncCommand("new_scheme", args => NewSchemeAsync(OptionalString(args, "name"), OptionalString(args, "description"),
            OptionalStrings(args, "tags")));
        AsyncCommand("set_scheme_details", args => SetSchemeDetailsAsync(OptionalString(args, "name"), OptionalString(args, "description"),
            OptionalStrings(args, "tags")));
        Command("add_part", args => AddPart(RequiredInt(args, "catalogIndex"), RequiredFloat(args, "x"), RequiredFloat(args, "y")));
        Command("move_part", args => MovePart(RequiredInt(args, "index"), RequiredFloat(args, "x"), RequiredFloat(args, "y")));
        Command("remove_element", args => RemoveElement(RequiredInt(args, "index")));
        Command("get_cable_route", args => GetCableRoute(RequiredInt(args, "index")));
        Command("set_cable_route", args => SetCableRoute(RequiredInt(args, "index"),
            GetArgument(args, "bendPoints")?.Deserialize<List<AiBendPoint>>(JsonOptions) ?? []));
        Command("replace_part", args => ReplacePart(RequiredInt(args, "index"), RequiredInt(args, "catalogIndex")));
        Command("attach_cable", args => AttachCable(RequiredInt(args, "index"), RequiredString(args, "end"),
            RequiredInt(args, "partIndex"), RequiredString(args, "pin")));
        Command("connect", args => Connect(RequiredInt(args, "fromIndex"), RequiredString(args, "fromPin"),
            RequiredInt(args, "toIndex"), RequiredString(args, "toPin"), OptionalString(args, "color")));
        Command("set_part_state", args => SetPartState(RequiredInt(args, "index"), OptionalString(args, "stateGroup"),
            RequiredString(args, "state")));
        Command("set_pot_position", args => SetPotentiometerPosition(RequiredInt(args, "index"), OptionalString(args, "potentiometer"),
            RequiredInt(args, "position")));
        Command("set_part_value", args => SetPartValue(RequiredInt(args, "index"), OptionalString(args, "value") ?? string.Empty));
        AsyncCommand("export_scheme", _ => ExportSchemeAsync());
        AsyncCommand("import_scheme", args => ImportSchemeAsync(RequiredString(args, "content")));
        Command("list_local_schemes", _ => ListLocalSchemes());
        AsyncCommand("save_local_scheme", args => SaveLocalSchemeAsync(OptionalBool(args, "overwrite")));
        AsyncCommand("load_local_scheme", args => LoadLocalSchemeAsync(RequiredString(args, "file")));
        AsyncCommand("delete_local_scheme", args => DeleteLocalSchemeAsync(RequiredString(args, "file")));
        AsyncCommand("answer_confirmation", args => AnswerConfirmationAsync(RequiredString(args, "answer")));
        Command("trace_path", args => TracePath(RequiredInt(args, "fromIndex"), RequiredString(args, "fromPin"),
            RequiredInt(args, "toIndex"), RequiredString(args, "toPin")));
        Command("get_signal", _ => GetSignal());
        Command("get_point_signal", args => GetPointSignal(RequiredInt(args, "index"), RequiredString(args, "pin")));
        Command("check_scheme", _ => CheckScheme());
    }

    /// <summary>
    /// get_scheme: the scheme currently open in the scheme editor, as it is at the moment of the call (including unsaved
    /// changes): its details, its parts (center, value, states, potentiometers, pin connections), and its cables.
    /// </summary>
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
                bends = ((CablePart)entry.element).BendPoints.Count,
                ends = entry.element.Points.Select(point => point.ConnectionPoints.Select(DescribePin))
            })
    };

    /// <summary>
    /// new_scheme: replaces the scheme with a new empty one; shows a confirmation first when the scheme has unsaved changes.
    /// </summary>
    /// <exception cref="AiBridgeException">A tag is unknown, the editor is busy, or another confirmation is open.</exception>
    private async Task<object> NewSchemeAsync(string? name, string? description, List<string>? tags)
    {
        ValidateTags(tags);
        return await ReplaceSchemeAsync("start a new scheme", new Circuit
        {
            Name = name ?? string.Empty,
            Description = description ?? string.Empty,
            Tags = tags ?? []
        });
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

    /// <summary>
    /// import_scheme: reads scheme JSON like the scheme editor's import and opens it; shows a confirmation first
    /// when the scheme has unsaved changes.
    /// </summary>
    /// <exception cref="InvalidDataException">The JSON is not a valid scheme.</exception>
    /// <exception cref="AiBridgeException">The editor is busy or another confirmation is open.</exception>
    private async Task<object> ImportSchemeAsync(string content)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var circuit = await ObjectJsonSerializer.ImportAsync<Circuit>(stream);
        return await ReplaceSchemeAsync("open a scheme from the repo", circuit);
    }

    /// <summary>
    /// list_local_schemes: the schemes saved locally.
    /// </summary>
    private object ListLocalSchemes() => PartsService.Schemes.Where(info => info.IsLocal)
        .Select(info => new { file = info.File, name = info.Name, description = info.Description, tags = info.Tags })
        .ToList();

    /// <summary>
    /// save_local_scheme: saves the open scheme locally, like the disk button.
    /// </summary>
    /// <exception cref="AiBridgeException">The editor is busy, or the name is empty or used by another local scheme.</exception>
    private async Task<object> SaveLocalSchemeAsync(bool overwrite)
    {
        EnsureNotFrozen();
        await EnsureCanSaveLocallyAsync(LocalLibraryService.Schemes, "scheme", Circuit.Name,
            editorState.SchemeEditor.Source is { IsLocal: true } source ? source.File : null, overwrite);
        await Scheme.SaveLocallyAsync();
        return new { file = editorState.SchemeEditor.Source!.File, warning = LocalSaveWarning };
    }

    /// <summary>
    /// load_local_scheme: opens a scheme saved locally; shows a confirmation first when the open scheme has unsaved changes.
    /// </summary>
    /// <exception cref="AiBridgeException">No local scheme has the file name, the editor is busy, or another confirmation is open.</exception>
    private async Task<object> LoadLocalSchemeAsync(string file)
    {
        var scheme = FindLocalScheme(file);
        await using var stream = await PartsService.LoadSchemeAsync(scheme);
        var circuit = await ObjectJsonSerializer.ImportAsync<Circuit>(stream);
        return await ReplaceSchemeAsync("open a locally saved scheme", circuit, scheme);
    }

    /// <summary>
    /// delete_local_scheme: deletes a scheme saved locally. When it is open in the editor, it stays there unsaved.
    /// </summary>
    /// <exception cref="AiBridgeException">No local scheme has the file name.</exception>
    private async Task<object> DeleteLocalSchemeAsync(string file)
    {
        await PartsService.DeleteLocalSchemeAsync(FindLocalScheme(file).File);
        if (editorState.SchemeEditor.Source is { IsLocal: true } source && source.File == file)
        {
            editorState.SchemeEditor.Source = null;
        }
        return new { deleted = file };
    }

    /// <exception cref="AiBridgeException">No local scheme has the file name.</exception>
    private GwireSchemeInfo FindLocalScheme(string file) =>
        PartsService.Schemes.FirstOrDefault(info => info.IsLocal && info.File == file)
            ?? throw new AiBridgeException($"No local scheme has the file name '{file}'. Use list_local_schemes.");

    /// <summary>
    /// Replaces the open scheme. When it has unsaved changes, shows a confirmation and returns without waiting for the
    /// answer; the scheme is replaced after the user or the AI (answer_confirmation) answers yes.
    /// </summary>
    /// <param name="action">What the AI wants to do, for the confirmation text.</param>
    /// <param name="circuit">The new scheme.</param>
    /// <param name="source">The local scheme it was opened from, or null.</param>
    /// <exception cref="AiBridgeException">The editor is busy or another confirmation is open.</exception>
    private async Task<object> ReplaceSchemeAsync(string action, Circuit circuit, GwireSchemeInfo? source = null)
    {
        EnsureNotFrozen();
        if (!Scheme.HasUnsavedChanges)
        {
            await Scheme.SetCircuit(circuit, source);
            return new { };
        }
        if (confirmation.IsShown)
        {
            throw new AiBridgeException("The user has another confirmation open in the app. Ask the user to answer it, then try again.");
        }

        schemeReplacement = ReplaceSchemeAfterConfirmationAsync(action, circuit, source);
        return new
        {
            confirmationShown = true,
            message = "The scheme was not replaced yet: it has unsaved changes and the app shows a confirmation whether to "
                + "discard them. If you made all the changes yourself, answer it with answer_confirmation. If the user made "
                + "some of them or you are not sure, ask the user first. Other tools are refused until it is answered."
        };
    }

    /// <summary>
    /// Shows the confirmation, waits for the answer, and replaces the scheme when it is yes.
    /// </summary>
    /// <exception cref="AiBridgeException">The editor is busy.</exception>
    private async Task<ConfirmationResult> ReplaceSchemeAfterConfirmationAsync(string action, Circuit circuit, GwireSchemeInfo? source)
    {
        var result = await confirmation.ShowAsync("Unsaved changes",
            $"The AI wants to {action}. This scheme has unsaved changes. Do you want to discard them?");
        if (result == ConfirmationResult.YES)
        {
            EnsureNotFrozen();
            await Scheme.SetCircuit(circuit, source);
            SchemeReplaced?.Invoke();
        }
        return result;
    }

    /// <summary>
    /// answer_confirmation: closes the confirmation shown by new_scheme or import_scheme with yes or no. When the user
    /// already answered it in the app, returns the user's answer.
    /// </summary>
    /// <exception cref="AiBridgeException">The answer is not yes or no, no confirmation was shown, or the editor is busy.</exception>
    private async Task<object> AnswerConfirmationAsync(string answer)
    {
        var result = answer switch
        {
            "yes" => ConfirmationResult.YES,
            "no" => ConfirmationResult.NO,
            _ => throw new AiBridgeException($"Unknown answer '{answer}'. Use yes or no.")
        };
        var replacement = schemeReplacement ?? throw new AiBridgeException("No confirmation is waiting for an answer.");
        if (!replacement.IsCompleted)
        {
            await confirmation.AnswerAsync(result);
        }

        schemeReplacement = null;
        var replaced = await replacement == ConfirmationResult.YES;
        return new { answer = replaced ? "yes" : "no", schemeReplaced = replaced };
    }

    /// <summary>
    /// add_part: places a copy of a catalog part with its center at x, y and returns its element index.
    /// </summary>
    private object AddPart(int catalogIndex, float x, float y)
    {
        var catalogPart = FindCatalogPart(catalogIndex).Part;
        Execute(AddPartAction.CreatePart(Circuit, editorState.SchemeEditor, catalogPart, new Point(x, y)));
        return new { index = Circuit.Parts.Count - 1 };
    }

    /// <summary>
    /// move_part: moves a part so its center is at x, y.
    /// </summary>
    private object MovePart(int index, float x, float y)
    {
        var part = GetCircuitPart(index);
        var after = new Point(x - part.SvgLocalPosition.X - part.Width / 2f, y - part.SvgLocalPosition.Y - part.Height / 2f);
        Execute(new MovePartAction(part, part.SchemePosition.Copy(), after));
        return new { };
    }

    /// <summary>
    /// get_cable_route: the route of one cable in scheme coordinates: the positions of its two ends and its bend
    /// points with their corner style.
    /// </summary>
    private object GetCableRoute(int index)
    {
        var cable = GetCable(index);
        return new
        {
            ends = cable.Points.Select(point => new { x = point.LocalPosition.X, y = point.LocalPosition.Y }),
            bendPoints = cable.BendPoints.Select(bend => new AiBendPoint { X = bend.X, Y = bend.Y, Rounded = bend.IsRounded })
        };
    }

    /// <summary>
    /// set_cable_route: replaces all bend points of a cable (an empty list makes it straight) as one history entry.
    /// </summary>
    private object SetCableRoute(int index, List<AiBendPoint> bendPoints)
    {
        var cable = GetCable(index);
        Execute(new ChangeCableRouteAction(cable, cable.BendPoints,
            bendPoints.Select(bend => new CableBendPoint(bend.X, bend.Y, bend.Rounded))));
        return new { };
    }

    /// <summary>
    /// remove_element: removes a part or a cable from the scheme; cables attached to a removed part stay with loose
    /// ends.
    /// </summary>
    private object RemoveElement(int index)
    {
        Execute(new RemovePartAction(Circuit, editorState.SchemeEditor, GetElement(index)));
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

    /// <summary>
    /// replace_part: replaces a scheme part with a copy of a catalog part at the same element index and center. The new
    /// part keeps the scheme's value text, the values of pairs with the same type and name, the positions of
    /// potentiometers with the same name, and the active states whose group and state labels it also has. Its cables
    /// are disconnected and their ends stay where they were; returns which end was on which old pin.
    /// </summary>
    private object ReplacePart(int index, int catalogIndex)
    {
        var oldPart = GetCircuitPart(index);
        var newPart = FindCatalogPart(catalogIndex).Part.Clone();
        newPart.ResetStates();
        newPart.SchemePosition = new Point(
            oldPart.SchemePosition.X + oldPart.SvgLocalPosition.X + oldPart.Width / 2f - newPart.SvgLocalPosition.X - newPart.Width / 2f,
            oldPart.SchemePosition.Y + oldPart.SvgLocalPosition.Y + oldPart.Height / 2f - newPart.SvgLocalPosition.Y - newPart.Height / 2f);
        newPart.CustomTextValue = oldPart.CustomTextValue;
        foreach (var pair in newPart.ConnectionPairs)
        {
            var oldPair = oldPart.ConnectionPairs.FirstOrDefault(candidate => candidate.GetType() == pair.GetType() && candidate.Name == pair.Name);
            if (oldPair is not null)
            {
                pair.CopyValuesFrom(oldPair);
                if (pair is Potentiometer potentiometer)
                {
                    potentiometer.Position = ((Potentiometer)oldPair).Position;
                }
            }
        }
        var keptStates = new List<string>();
        foreach (var group in newPart.StateGroups)
        {
            var activeLabel = oldPart.StateGroups.FirstOrDefault(candidate => candidate.Label == group.Label)?.ActiveState?.Label;
            if (group.States.FirstOrDefault(state => state.Label == activeLabel) is { } state)
            {
                group.ActiveState = state;
                keptStates.Add($"{group.Label}: {state.Label}");
            }
        }

        var connections = oldPart.Points.SelectMany(point => point.ConnectionPoints.Select(connected => new
        {
            oldPin = PinName(point),
            cable = connected.Owner is CablePart ? Circuit.Parts.IndexOf(connected.Owner) : (int?)null,
            end = connected.Owner is CablePart cable ? (ReferenceEquals(cable.Points[0], connected) ? "start" : "end") : null,
            connectedTo = connected.Owner is CablePart ? null : DescribePin(connected)
        })).ToList();
        var oldStates = oldPart.StateGroups.Where(group => group.ActiveState is not null)
            .Select(group => $"{group.Label}: {group.ActiveState!.Label}").ToList();
        Execute(new ReplacePartAction(Circuit, editorState.SchemeEditor, oldPart, newPart));
        return new
        {
            index,
            disconnected = connections,
            oldStates,
            keptStates,
            pins = newPart.Points.Select(PinName)
        };
    }

    /// <summary>
    /// attach_cable: moves one end of an existing cable onto a pin and connects it there, like dragging the end onto the
    /// pin; the cable keeps its route and color.
    /// </summary>
    private object AttachCable(int index, string end, int partIndex, string pin)
    {
        var cable = GetCable(index);
        var cableEnd = end switch
        {
            "start" => cable.Points[0],
            "end" => cable.Points[1],
            _ => throw new AiBridgeException("The end must be \"start\" or \"end\".")
        };
        var target = GetPin(GetCircuitPart(partIndex), pin);
        EnsureNotFrozen();
        var before = cableEnd.LocalPosition.Copy();
        var beforeConnections = cableEnd.ConnectionPoints.ToArray();
        foreach (var connected in beforeConnections)
        {
            cableEnd.Disconnect(connected);
        }
        cableEnd.Connect(target);
        Scheme.History.addRedoAction(new MoveCablePointAction(cableEnd, before, beforeConnections));
        return new { };
    }

    /// <summary>Connects a cable end like dropping it on a pin: the change is applied, then recorded.</summary>
    private void ConnectCableEnd(ConnectionPoint end, ConnectionPoint pin)
    {
        var before = end.LocalPosition.Copy();
        var beforeConnections = end.ConnectionPoints.ToArray();
        end.Connect(pin);
        Scheme.History.addRedoAction(new MoveCablePointAction(end, before, beforeConnections));
    }

    /// <summary>
    /// set_part_state: switches a part to a state of one of its state groups.
    /// </summary>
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

    /// <summary>
    /// set_pot_position: turns a potentiometer of a part to a position.
    /// </summary>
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

    /// <summary>
    /// set_part_value: sets the value text shown on a part.
    /// </summary>
    private object SetPartValue(int index, string value)
    {
        Execute(new ChangePartValueAction(GetCircuitPart(index), value));
        return new { };
    }

    /// <summary>
    /// export_scheme: the file name and JSON content of the scheme.
    /// </summary>
    private Task<object> ExportSchemeAsync() => ExportAsync(Circuit, Circuit.Name, "scheme");

    /// <summary>
    /// trace_path: whether and how two pins are connected, as a list of pins.
    /// </summary>
    private object TracePath(int fromIndex, string fromPin, int toIndex, string toPin)
    {
        var path = GetPin(GetElement(fromIndex), fromPin).FindPathTo(GetPin(GetElement(toIndex), toPin));
        return new { connected = path.Count > 0, path = path.Select(DescribePin) };
    }

    /// <summary>
    /// get_signal: whether each coil is heard, and the signal at each output.
    /// </summary>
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

    /// <summary>
    /// get_point_signal: the coil signals at one pin.
    /// </summary>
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
    /// signal popup shows them.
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

        return new
        {
            reached = true,
            combined = DescribeSpectrum(signals.Values.Aggregate(default(SignalSpectrum), (total, signal) => total.Combine(signal.Spectrum))),
            coils = signals.Select(entry => new
            {
                index = Circuit.Parts.FindIndex(element => element is CircuitPart part && part.ConnectionPairs.Contains(entry.Key)),
                coil = entry.Key.Name,
                spectrum = DescribeSpectrum(entry.Value.Spectrum)
            })
        };
    }

    /// <summary>
    /// The bass, mids, and treble levels of a spectrum in dB.
    /// </summary>
    private static object DescribeSpectrum(SignalSpectrum spectrum) => new
    {
        bassDb = Math.Round(SignalSpectrum.ToDecibels(spectrum.Bass), 1),
        midsDb = Math.Round(SignalSpectrum.ToDecibels(spectrum.Mids), 1),
        trebleDb = Math.Round(SignalSpectrum.ToDecibels(spectrum.Treble), 1)
    };

    /// <summary>
    /// check_scheme: cable ends and part pins with nothing connected.
    /// </summary>
    private object CheckScheme() => new
    {
        unconnectedCableEnds = Circuit.Parts.OfType<CablePart>()
            .SelectMany(cable => cable.Points.Where(point => point.ConnectionPoints.Count == 0))
            .Select(DescribePin),
        unconnectedPins = Circuit.Parts.OfType<CircuitPart>()
            .SelectMany(part => part.Points.Where(point => point.ConnectionPoints.Count == 0))
            .Select(DescribePin)
    };

    /// <summary>
    /// Executes and records an undoable action.
    /// </summary>
    /// <exception cref="AiBridgeException">The editor is busy.</exception>
    private void Execute(IUndoableAction action)
    {
        if (!Scheme.ExecuteAction(action))
        {
            throw BusyException();
        }
    }

    /// <summary>
    /// Checks that the scheme history accepts changes.
    /// </summary>
    /// <exception cref="AiBridgeException">The editor is busy.</exception>
    private void EnsureNotFrozen()
    {
        if (Scheme.History.IsFrozen)
        {
            throw BusyException();
        }
    }

    /// <summary>
    /// The error for a busy scheme editor.
    /// </summary>
    private static AiBridgeException BusyException() =>
        new("The scheme editor is busy (the user is dragging, exporting, or loading). Try again.");

    /// <summary>
    /// Returns the scheme element (part or cable) with the given index.
    /// </summary>
    /// <exception cref="AiBridgeException">No element has the index.</exception>
    private BaseCircuitPart GetElement(int index) => index >= 0 && index < Circuit.Parts.Count
        ? Circuit.Parts[index]
        : throw new AiBridgeException($"The scheme has no element with index {index}. Use get_scheme.");

    /// <summary>
    /// Returns the part with the given element index.
    /// </summary>
    /// <exception cref="AiBridgeException">The element does not exist or is a cable.</exception>
    private CircuitPart GetCircuitPart(int index) => GetElement(index) as CircuitPart
        ?? throw new AiBridgeException($"The element {index} is a cable, not a part.");

    /// <summary>
    /// Returns the cable with the given element index.
    /// </summary>
    /// <exception cref="AiBridgeException">The element does not exist or is a part.</exception>
    private CablePart GetCable(int index) => GetElement(index) as CablePart
        ?? throw new AiBridgeException($"The element {index} is a part, not a cable.");

    /// <summary>
    /// Returns the pin of an element by label or "#index".
    /// </summary>
    /// <exception cref="AiBridgeException">The pin does not exist or the label is not unique.</exception>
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

    /// <summary>
    /// Describes a pin as element index, element name, and pin name.
    /// </summary>
    private object DescribePin(ConnectionPoint point) => new
    {
        index = Circuit.Parts.IndexOf(point.Owner),
        element = point.Owner.Name,
        pin = PinName(point)
    };

    /// <summary>
    /// The center of a part in scheme coordinates.
    /// </summary>
    private static object GetCenter(CircuitPart part) => new
    {
        x = part.SchemePosition.X + part.SvgLocalPosition.X + part.Width / 2f,
        y = part.SchemePosition.Y + part.SvgLocalPosition.Y + part.Height / 2f
    };

    /// <summary>
    /// The position of a pin in scheme coordinates.
    /// </summary>
    private static Point GetSchemePosition(ConnectionPoint point) => point.Owner is CircuitPart part
        ? new Point(part.SchemePosition.X + point.LocalPosition.X, part.SchemePosition.Y + point.LocalPosition.Y)
        : point.LocalPosition.Copy();
}
