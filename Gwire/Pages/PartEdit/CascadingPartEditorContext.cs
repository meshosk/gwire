using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Services;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// The part editor's model, cascaded from <see cref="PartEditor"/> to the sidebar tabs and the canvas.
/// Components read the edited part and the selection through <see cref="Model"/> and change them only with
/// <see cref="ChangeModel"/> (undoable) or <see cref="Select"/> (selection, not undoable). This is a rule, not enforced by types.
/// After every change <c>changed</c> runs; it is created with the page as receiver, so the page and every
/// component that takes this context re-render.
/// </summary>
public class CascadingPartEditorContext(PartEditorState state, UndoRedoService.UndoRedoHistoryWrapper history,
    GwirePartsService gwireParts, EventCallback changed)
{
    /// <summary>The edited part and the editor selection (point, state group, state, connection group, tab).</summary>
    public PartEditorState Model => state;

    /// <summary>
    /// The part editor history. <see cref="ChangeModel"/> adds entries to it; use it directly for undo, redo and their state.
    /// </summary>
    public UndoRedoService.UndoRedoHistoryWrapper History { get; } = history;

    private static readonly JsonSerializerOptions snapshotOptions = new()
    {
        ReferenceHandler = ReferenceHandler.Preserve
    };

    /// <summary>
    /// Runs <paramref name="change"/> as one undoable edit. Every change of the edited part must go through
    /// this method. A history entry is added only when the part really changed; if the change throws, the model is restored.
    /// </summary>
    public Task ChangeModel(Action<PartEditorState> change)
    {
        var before = state.CaptureSnapshot();
        try
        {
            change(state);
            var after = state.CaptureSnapshot();
            // Compare the cloned graphs so unchanged values and clicks do not create history entries.
            if (JsonSerializer.Serialize(before.Part, snapshotOptions) != JsonSerializer.Serialize(after.Part, snapshotOptions))
            {
                History.addRedoAction(new PartSnapshotAction(state, before));
            }
        }
        catch
        {
            state.RestoreSnapshot(before);
            throw;
        }

        return changed.InvokeAsync();
    }

    /// <summary>
    /// Runs a selection change (selected point, state group, state, connection group, tab), which is not recorded in the history.
    /// </summary>
    public Task Select(Action<PartEditorState> select)
    {
        select(state);
        return changed.InvokeAsync();
    }

    /// <summary>
    /// Replaces the edited part (new, opened, or imported), clears the history, and selects the first state of the
    /// first state group. Remembers the part as the last opened.
    /// </summary>
    /// <param name="part">The new edited part.</param>
    /// <param name="source">The repository or local part it was opened from, or null.</param>
    public async Task SetEditedPart(CircuitPart part, GwirePartInfo? source)
    {
        History.Clear();
        state.LastOpenedRestored = true;
        state.EditedPart = part;
        state.Source = source;

        if (part.Width <= 0)
        {
            part.Width = 500;
        }

        if (part.Height <= 0)
        {
            part.Height = 500;
        }

        state.SelectedPointInEditor = null;
        state.ActiveStateGroupIndex = 0;
        await SelectState(state.ActiveStateGroupInEditor.States.FirstOrDefault());
        await gwireParts.SetLastOpenedPartAsync(source);
    }

    /// <summary>
    /// Selects the state to edit and its first connection group. The part's saved active state is not changed.
    /// </summary>
    public Task SelectState(PartState? partState) => Select(editor =>
    {
        editor.ActiveStateInEditor = partState;
        editor.ActiveConnectionGroup = editor.ActiveStateInEditor?.ConnectionGroups.FirstOrDefault();
    });

    /// <summary>
    /// Delete key and the Delete button: deletes the selected free point, or the whole pair with all its points
    /// when the selected point belongs to a pair.
    /// </summary>
    public Task DeleteSelectedPoint() => ChangeModel(editor =>
    {
        if (editor.SelectedPointInEditor is not { } point)
        {
            return;
        }

        if (editor.EditedPart.ConnectionPairs.FirstOrDefault(pair => pair.Contains(point)) is { } pair)
        {
            editor.EditedPart.RemovePair(pair);
        }
        else
        {
            editor.EditedPart.RemovePoint(point);
        }

        editor.SelectedPointInEditor = null;
    });

    /// <summary>
    /// Canvas click in the States tab and the "Selected point to group" button: adds the point to the
    /// connection group, or removes it when it is already there.
    /// </summary>
    public Task TogglePointInGroup(ConnectionGroup group, ConnectionPoint point) => ChangeModel(editor =>
    {
        if (!group.ConnectedPints.Remove(point))
        {
            group.ConnectedPints.Add(point);
        }
    });

    /// <summary>
    /// "Show value" in the pairs and potentiometers editors: shows or hides the pair's value text; a shown text starts
    /// in the middle between the pair's points.
    /// </summary>
    public Task SetPairValueShown(ConnectionPair pair, bool shown) => ChangeModel(editor =>
    {
        pair.ShowValue = shown;
        if (shown)
        {
            pair.ValuePosition = pair.GetDefaultValuePosition();
        }
    });
}
