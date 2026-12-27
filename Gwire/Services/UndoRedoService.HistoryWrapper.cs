using Gwire.UndoRedo;

namespace Gwire.Services;

public sealed partial class UndoRedoService
{
    /// <summary>
    /// The undo/redo history of one document.
    /// </summary>
    public sealed class UndoRedoHistoryWrapper
    {
        public bool HasEntries => undoActions.Count > 0 || redoActions.Count > 0;
        public bool IsFrozen => freezeCount > 0;
        public bool CanUndo => !IsFrozen && undoActions.Count > 0;
        public bool CanRedo => !IsFrozen && redoActions.Count > 0;

        private readonly Stack<IUndoableAction> undoActions = new();
        private readonly Stack<IUndoableAction> redoActions = new();
        private int freezeCount;

        public event Action? Changed;

        /// <summary>
        /// Raised by <see cref="Freeze"/> and <see cref="Unfreeze"/>, which do not raise <see cref="Changed"/>: freezing
        /// changes only what the toolbar enables, so the page does not re-render on every drag or click.
        /// </summary>
        public event Action? FrozenChanged;

        /// <summary>
        /// Adds an already completed modification without applying it again.
        /// </summary>
        public void addRedoAction(IUndoableAction action)
        {
            ArgumentNullException.ThrowIfNull(action);
            undoActions.Push(action);
            redoActions.Clear();
            Changed?.Invoke();
        }

        public void Undo()
        {
            if (!CanUndo)
            {
                return;
            }

            var action = undoActions.Peek();
            action.Undo();
            undoActions.Pop();
            redoActions.Push(action);
            Changed?.Invoke();
        }

        public void Redo()
        {
            if (!CanRedo)
            {
                return;
            }

            var action = redoActions.Peek();
            action.Redo();
            redoActions.Pop();
            undoActions.Push(action);
            Changed?.Invoke();
        }

        /// <summary>
        /// Clears actions and frozen state for this document without removing subscriptions.
        /// </summary>
        public void Clear()
        {
            undoActions.Clear();
            redoActions.Clear();
            freezeCount = 0;
            Changed?.Invoke();
        }

        /// <summary>
        /// Blocks Undo and Redo during an edit. Completed changes can still be added.
        /// Each Freeze call must be balanced by an Unfreeze call.
        /// </summary>
        public void Freeze()
        {
            freezeCount++;
            FrozenChanged?.Invoke();
        }

        public void Unfreeze()
        {
            if (freezeCount > 0)
            {
                freezeCount--;
                FrozenChanged?.Invoke();
            }
        }
    }
}
