using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

public partial class PartStateGroupComponent
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    #endregion

    private List<PartStateGroup> StateGroups => Context.Model.EditedPart.StateGroups;

    private PartStateGroup? ActiveStateGroupInEditor => StateGroups.ElementAtOrDefault(Context.Model.ActiveStateGroupIndex);

    private async Task SelectStateGroup(int index)
    {
        await Context.Select(editor => editor.ActiveStateGroupIndex = index);
        await Context.SelectState(StateGroups[index].States.FirstOrDefault());
    }

    private async Task AddStateGroup()
    {
        var group = new PartStateGroup();
        var number = 1;
        while (StateGroups.Any(existing => string.Equals(existing.Label, group.Label, StringComparison.OrdinalIgnoreCase)))
        {
            group.Label = $"State {number++}";
        }

        await Context.ChangeModel(editor => editor.EditedPart.StateGroups.Add(group));
        await SelectStateGroup(StateGroups.Count - 1);
    }

    private async Task RemoveStateGroup()
    {
        if (StateGroups.Count <= 1)
        {
            return;
        }

        var index = Context.Model.ActiveStateGroupIndex;
        await Context.ChangeModel(editor =>
        {
            editor.EditedPart.StateGroups.RemoveAt(index);
            // The index must stay valid: the snapshot taken after the change reads the active state group.
            editor.ActiveStateGroupIndex = Math.Min(index, editor.EditedPart.StateGroups.Count - 1);
        });
        await SelectStateGroup(Context.Model.ActiveStateGroupIndex);
    }

    private Task SetStateGroupLabel(string value)
    {
        if (ActiveStateGroupInEditor is not { } group)
        {
            return Task.CompletedTask;
        }

        return Context.ChangeModel(editor => group.Label = value ?? string.Empty);
    }

    private async Task AddState()
    {
        if (ActiveStateGroupInEditor is not { } group)
        {
            return;
        }

        var state = new PartState { Label = $"State {group.States.Count + 1}" };
        await Context.ChangeModel(editor => group.States.Add(state));
        await Context.SelectState(state);
    }

    private Task CopyState(PartState state)
    {
        if (ActiveStateGroupInEditor is not { } group)
        {
            return Task.CompletedTask;
        }

        return Context.ChangeModel(editor =>
        {
            group.States.Add(new PartState
            {
                Label = $"{state.Label} copy",
                ConnectionGroups = state.ConnectionGroups.Select(connectionGroup => new ConnectionGroup
                {
                    ConnectedPints = connectionGroup.ConnectedPints.ToList()
                }).ToList()
            });
        });
    }

    private async Task RemoveState(PartState state)
    {
        if (ActiveStateGroupInEditor is not { } group || !group.States.Contains(state))
        {
            return;
        }

        await Context.ChangeModel(editor =>
        {
            group.States.Remove(state);
            // Keep the saved active state valid; the editor selection below does not change it.
            if (ReferenceEquals(group.ActiveState, state))
            {
                group.ActiveState = group.States.FirstOrDefault();
            }
        });
        if (ReferenceEquals(Context.Model.ActiveStateInEditor, state))
        {
            await Context.SelectState(group.States.FirstOrDefault());
        }
    }
}
