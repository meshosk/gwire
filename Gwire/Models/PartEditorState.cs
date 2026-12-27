using Gwire.Models.Base;
using Gwire.Services;

namespace Gwire.Models;

/// <summary>
/// Holds the edited part and editor selections across navigation within the application.
/// </summary>
public sealed class PartEditorState
{
    /// <summary>
    /// The part currently being edited, including its points, states, and SVG background.
    /// </summary>
    public CircuitPart EditedPart { get; set; } = new();

    /// <summary>
    /// The repository or local part the edited part was opened from or saved to, or null for a new or imported part.
    /// </summary>
    public GwirePartInfo? Source { get; set; }

    /// <summary>
    /// Whether the part opened last before a reload was already looked up, or another one was set since.
    /// </summary>
    public bool LastOpenedRestored { get; set; }

    /// <summary>
    /// The connection point selected for editing, or null when no point is selected.
    /// </summary>
    public ConnectionPoint? SelectedPointInEditor { get; set; }

    /// <summary>
    /// The state currently being edited within the active state group.
    /// </summary>
    public PartState? ActiveStateInEditor { get; set; }

    /// <summary>
    /// The zero-based index of the state group currently being edited.
    /// </summary>
    public int ActiveStateGroupIndex { get; set; }

    /// <summary>
    /// The state group selected by ActiveStateGroupIndex in the edited part.
    /// </summary>
    public PartStateGroup ActiveStateGroupInEditor => EditedPart.StateGroups[ActiveStateGroupIndex];

    /// <summary>
    /// The connection group whose point membership can be toggled by clicking canvas points, or null when none is active.
    /// </summary>
    public ConnectionGroup? ActiveConnectionGroup { get; set; }

    /// <summary>
    /// The zero-based index of the selected sidebar tab: Part, Points, or States.
    /// </summary>
    public int ActiveTabIndex { get; set; }

    /// <summary>
    /// Captures a clone of the edited part and the selection as indices into it.
    /// </summary>
    public PartSnapshot CaptureSnapshot() => new(
        EditedPart.Clone(),
        SelectedPointInEditor is null ? -1 : EditedPart.Points.IndexOf(SelectedPointInEditor),
        ActiveStateGroupIndex,
        ActiveStateInEditor is null ? -1 : ActiveStateGroupInEditor.States.IndexOf(ActiveStateInEditor),
        ActiveConnectionGroup is null ? -1 : ActiveStateInEditor?.ConnectionGroups.IndexOf(ActiveConnectionGroup) ?? -1);

    /// <summary>
    /// Restores the edited part and the selection captured by <see cref="CaptureSnapshot"/>.
    /// </summary>
    public void RestoreSnapshot(PartSnapshot snapshot)
    {
        // Each restoration gets a fresh graph; further edits must not mutate the stored snapshot.
        EditedPart = snapshot.Part.Clone();
        SelectedPointInEditor = EditedPart.Points.ElementAtOrDefault(snapshot.SelectedPointIndex);
        ActiveStateGroupIndex = snapshot.StateGroupIndex;
        ActiveStateInEditor = ActiveStateGroupInEditor.States.ElementAtOrDefault(snapshot.StateIndex);
        ActiveConnectionGroup = ActiveStateInEditor?.ConnectionGroups.ElementAtOrDefault(snapshot.ConnectionGroupIndex);
    }
}
