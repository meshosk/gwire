using Gwire.Models;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// Everything the part editor's sub-components need, cascaded once from <see cref="PartEditor"/>.
/// Both callbacks are created with the page as receiver, so the page and its canvas re-render after them.
/// </summary>
public class CascadingPartEditorContext(PartEditorState state, EventCallback<Action> executeEdit,
    EventCallback<Action> select, Func<bool> isDisabled)
{
    /// <summary>The edited part and the editor selection (point, state group, state, connection group).</summary>
    public PartEditorState State { get; } = state;

    /// <summary>True while the edit history is frozen; editing controls are disabled.</summary>
    public bool Disabled => isDisabled();

    /// <summary>Runs a model change as one undoable edit.</summary>
    public EventCallback<Action> ExecuteEdit { get; } = executeEdit;

    /// <summary>Runs a selection change, which is not recorded in the edit history.</summary>
    public EventCallback<Action> Select { get; } = select;
}
