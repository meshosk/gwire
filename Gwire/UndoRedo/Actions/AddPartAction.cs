using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Adds a part or a cable to the end of the scheme; the exact reverse of <see cref="RemovePartAction"/>.
/// </summary>
public sealed class AddPartAction : IUndoableAction
{
    /// <summary>
    /// Length of a new cable in scheme units.
    /// </summary>
    public const float NewCableLength = 200;

    private readonly RemovePartAction removal;

    /// <summary>
    /// Prepares adding the part; the scheme changes only in <see cref="Redo"/>.
    /// </summary>
    public AddPartAction(Circuit circuit, SchemeEditorState editor, BaseCircuitPart part)
    {
        removal = new RemovePartAction(circuit, editor, part, circuit.Parts.Count);
    }

    /// <summary>
    /// Creates the action for a new horizontal cable, <see cref="NewCableLength"/> long and centered on the position.
    /// </summary>
    public static AddPartAction CreateCable(Circuit circuit, SchemeEditorState editor, Point position)
    {
        var cableNumber = circuit.Parts.OfType<CablePart>().Count() + 1;
        var cable = new CablePart
        {
            Name = $"Cable {cableNumber}"
        };

        cable.Points[0].LocalPosition = new Point(position.X - NewCableLength / 2, position.Y);
        cable.Points[1].LocalPosition = new Point(position.X + NewCableLength / 2, position.Y);
        return new AddPartAction(circuit, editor, cable);
    }

    /// <summary>
    /// Creates the action for a copy of the selected part in its default states and with the next coil colors. The copy is
    /// centered on the position; without one it goes to a default place, shifted for every next part.
    /// </summary>
    public static AddPartAction CreatePart(Circuit circuit, SchemeEditorState editor, CircuitPart selectedPart, Point? position = null)
    {
        var part = selectedPart.Clone();
        part.ResetStates();
        AssignCoilColors(circuit, part);
        if (position is { } center)
        {
            part.SchemePosition = part.GetPositionForCenter(center);
        }
        else
        {
            var partNumber = circuit.Parts.OfType<CircuitPart>().Count();
            part.SchemePosition = new Point(150 + partNumber * 25, 150 + partNumber * 25);
        }
        return new AddPartAction(circuit, editor, part);
    }

    /// <summary>
    /// Gives the coils of a part about to be added the next main color by the number of parts with coils in the circuit,
    /// lighter for every next coil of the part.
    /// </summary>
    public static void AssignCoilColors(Circuit circuit, CircuitPart part)
    {
        part.SetCoilColors(circuit.Parts.OfType<CircuitPart>().Count(circuitPart => circuitPart.ConnectionPairs.OfType<CoilPair>().Any()));
    }

    public void Undo() => removal.Redo();
    public void Redo() => removal.Undo();
}
