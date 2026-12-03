using Gwire.Models;
using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

public partial class PartStateGroupComponent
{
    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    private List<PartStateGroup> StateGroups => Context.State.EditedPart.StateGroups;

    private PartStateGroup? ActiveStateGroupInEditor => StateGroups.ElementAtOrDefault(Context.State.ActiveStateGroupIndex);

    private async Task SelectStateGroup(int index)
    {
        await Context.Select.InvokeAsync(() => Context.State.ActiveStateGroupIndex = index);
        await SelectActiveState(StateGroups[index].States.FirstOrDefault());
    }

    private async Task AddStateGroup()
    {
        var group = new PartStateGroup();
        var number = 1;
        while (StateGroups.Any(existing => string.Equals(existing.Label, group.Label, StringComparison.OrdinalIgnoreCase)))
        {
            group.Label = $"State {number++}";
        }

        await Context.ExecuteEdit.InvokeAsync(() => StateGroups.Add(group));
        await SelectStateGroup(StateGroups.IndexOf(group));
    }

    private async Task RemoveStateGroup()
    {
        if (StateGroups.Count <= 1)
        {
            return;
        }

        var index = Context.State.ActiveStateGroupIndex;
        await Context.ExecuteEdit.InvokeAsync(() => StateGroups.RemoveAt(index));
        await SelectStateGroup(Math.Min(index, StateGroups.Count - 1));
    }

    private async Task SetStateGroupLabel(string value)
    {
        if (ActiveStateGroupInEditor is not { } group)
        {
            return;
        }

        await Context.ExecuteEdit.InvokeAsync(() => group.Label = value ?? string.Empty);
    }

    private async Task AddState()
    {
        if (ActiveStateGroupInEditor is not { } group)
        {
            return;
        }

        var state = new PartState { Label = $"State {group.States.Count + 1}" };
        await Context.ExecuteEdit.InvokeAsync(() => group.States.Add(state));
        await SelectActiveState(state);
    }

    private async Task CopyState(PartState state)
    {
        if (ActiveStateGroupInEditor is not { } group)
        {
            return;
        }

        var copy = new PartState
        {
            Label = $"{state.Label} copy",
            ConnectionGroups = state.ConnectionGroups.Select(connectionGroup => new ConnectionGroup
            {
                ConnectedPints = connectionGroup.ConnectedPints.ToList()
            }).ToList()
        };
        await Context.ExecuteEdit.InvokeAsync(() => group.States.Add(copy));
    }

    private async Task RemoveState(PartState state)
    {
        if (ActiveStateGroupInEditor is not { } group || !group.States.Contains(state))
        {
            return;
        }

        await Context.ExecuteEdit.InvokeAsync(() =>
        {
            group.States.Remove(state);
            // Keep the saved active state valid; the editor selection below does not change it.
            if (ReferenceEquals(group.ActiveState, state))
            {
                group.ActiveState = group.States.FirstOrDefault();
            }
        });
        if (ReferenceEquals(Context.State.ActiveStateInEditor, state))
        {
            await SelectActiveState(group.States.FirstOrDefault());
        }
    }

    /// <summary>
    /// Selects the state to edit and its first connection group. The part's saved active state is not changed.
    /// </summary>
    private async Task SelectActiveState(PartState? state)
    {
        await Context.Select.InvokeAsync(() =>
        {
            Context.State.ActiveStateInEditor = state;
            Context.State.ActiveConnectionGroup = state?.ConnectionGroups.FirstOrDefault();
        });
    }
}
