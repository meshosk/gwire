using Gwire.Models;
using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

public partial class PartStateComponent
{
    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    [Parameter, EditorRequired]
    public PartState State { get; set; } = default!;

    [Parameter]
    public EventCallback<PartState> OnCopy { get; set; }

    [Parameter]
    public EventCallback<PartState> OnRemove { get; set; }

    /// <summary>
    /// The connection group tab follows the active connection group, whose points canvas clicks toggle.
    /// </summary>
    private int ActiveConnectionGroupIndex => Context.State.ActiveConnectionGroup is not { } group
        ? 0 : Math.Max(0, State.ConnectionGroups.IndexOf(group));

    private Task SelectConnectionGroup(int index) =>
        Context.Select.InvokeAsync(() => Context.State.ActiveConnectionGroup = State.ConnectionGroups.ElementAtOrDefault(index));

    private Task SetStateLabel(string value) => Context.ExecuteEdit.InvokeAsync(() => State.Label = value ?? string.Empty);

    private async Task AddConnectionGroup()
    {
        var group = new ConnectionGroup();
        await Context.ExecuteEdit.InvokeAsync(() => State.ConnectionGroups.Add(group));
        await Context.Select.InvokeAsync(() => Context.State.ActiveConnectionGroup = group);
    }

    private async Task RemoveActiveConnectionGroup(ConnectionGroup group)
    {
        if (!State.ConnectionGroups.Contains(group))
        {
            return;
        }

        var removeActiveGroup = ReferenceEquals(Context.State.ActiveConnectionGroup, group);
        await Context.ExecuteEdit.InvokeAsync(() => State.ConnectionGroups.Remove(group));
        if (removeActiveGroup)
        {
            await Context.Select.InvokeAsync(() => Context.State.ActiveConnectionGroup = State.ConnectionGroups.FirstOrDefault());
        }
    }
}
