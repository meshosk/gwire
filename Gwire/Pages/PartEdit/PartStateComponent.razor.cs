using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

public partial class PartStateComponent
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    [Parameter, EditorRequired]
    public PartState State { get; set; } = default!;

    [Parameter]
    public EventCallback<PartState> OnCopy { get; set; }

    [Parameter]
    public EventCallback<PartState> OnRemove { get; set; }

    #endregion

    /// <summary>
    /// The connection group tab follows the active connection group, whose points canvas clicks toggle.
    /// </summary>
    private int ActiveConnectionGroupIndex => Context.Model.ActiveConnectionGroup is not { } group
        ? 0 : Math.Max(0, State.ConnectionGroups.IndexOf(group));

    private Task SelectConnectionGroup(int index) =>
        Context.Select(editor => editor.ActiveConnectionGroup = State.ConnectionGroups.ElementAtOrDefault(index));

    private Task SetStateLabel(string value) => Context.ChangeModel(editor => State.Label = value ?? string.Empty);

    private async Task AddConnectionGroup()
    {
        var group = new ConnectionGroup();
        await Context.ChangeModel(editor => State.ConnectionGroups.Add(group));
        await Context.Select(editor => editor.ActiveConnectionGroup = group);
    }

    private async Task RemoveActiveConnectionGroup(ConnectionGroup group)
    {
        if (!State.ConnectionGroups.Contains(group))
        {
            return;
        }

        var removeActiveGroup = ReferenceEquals(Context.Model.ActiveConnectionGroup, group);
        await Context.ChangeModel(editor => State.ConnectionGroups.Remove(group));
        if (removeActiveGroup)
        {
            await Context.Select(editor => editor.ActiveConnectionGroup = State.ConnectionGroups.FirstOrDefault());
        }
    }
}
