using Gwire.Models;
using Gwire.Services;
using Gwire.UndoRedo;

namespace Gwire.Pages;

/// <summary>
/// The scheme editor's state and history, cascaded from <see cref="SchemeEditor"/> to the renderers and dialogs,
/// so they do not take the circuit, zoom, and source-ground pairs as parameters or inject the history themselves.
/// </summary>
public class CascadingSchemeEditorContext(SchemeEditorState state, UndoRedoService.UndoRedoHistoryWrapper history)
{
    /// <summary>The scheme, the selection, the zoom, and the source-ground pairs.</summary>
    public SchemeEditorState State { get; } = state;

    /// <summary>The scheme editor history. Use it directly for freezing and for recording a drag that is already applied.</summary>
    public UndoRedoService.UndoRedoHistoryWrapper History { get; } = history;

    /// <summary>
    /// Applies the action and records it as one undoable change. Does nothing while the history is frozen.
    /// </summary>
    /// <returns>True when the action was applied.</returns>
    public bool ExecuteAction(IUndoableAction action)
    {
        if (History.IsFrozen)
        {
            return false;
        }

        action.Redo();
        History.addRedoAction(action);
        return true;
    }
}
