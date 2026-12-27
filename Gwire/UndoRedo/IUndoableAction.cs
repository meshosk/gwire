namespace Gwire.UndoRedo;

/// <summary>
/// A user edit that can be undone and redone. It is recorded in a history after it was applied, so it has to store everything
/// needed to go both ways.
/// </summary>
public interface IUndoableAction
{
    /// <summary>
    /// Returns the model to the state before the edit.
    /// </summary>
    void Undo();

    /// <summary>
    /// Applies the edit; also used to apply it the first time.
    /// </summary>
    void Redo();
}
