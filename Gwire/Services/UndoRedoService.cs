using Gwire.UndoRedo;

namespace Gwire.Services;

/// <summary>
/// Keeps an independent undo/redo history for each id in <see cref="HistoryIds"/>.
/// </summary>
public sealed partial class UndoRedoService
{
    private readonly Dictionary<string, UndoRedoHistoryWrapper> histories = new(StringComparer.Ordinal);

    public UndoRedoHistoryWrapper getHistory(string historyId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(historyId);
        if (!histories.TryGetValue(historyId, out var history))
        {
            history = new UndoRedoHistoryWrapper();
            histories.Add(historyId, history);
        }

        return history;
    }
}
