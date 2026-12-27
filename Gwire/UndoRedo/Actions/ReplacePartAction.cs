using Gwire.Models;

namespace Gwire.UndoRedo.Actions;

/// <summary>
/// Replaces a scheme part with another part at the same element index. The cables of the old part are disconnected and
/// their ends stay where they were; undo puts the old part back with its connections.
/// </summary>
public class ReplacePartAction : IUndoableAction
{
    private readonly RemovePartAction removeOld;
    private readonly RemovePartAction removeNew;

    /// <summary>
    /// Prepares the replacement; the new part takes the index of the old one.
    /// </summary>
    public ReplacePartAction(Circuit circuit, SchemeEditorState editor, CircuitPart oldPart, CircuitPart newPart)
    {
        var index = circuit.Parts.IndexOf(oldPart);
        removeOld = new RemovePartAction(circuit, editor, oldPart, index);
        removeNew = new RemovePartAction(circuit, editor, newPart, index);
    }

    public void Undo()
    {
        removeNew.Redo();
        removeOld.Undo();
    }

    public void Redo()
    {
        removeOld.Redo();
        removeNew.Undo();
    }
}
