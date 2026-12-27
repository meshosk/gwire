using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

public partial class PartPointGroupComponent
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    [Parameter, EditorRequired]
    public ConnectionGroup Group { get; set; } = default!;

    [Parameter]
    public EventCallback<ConnectionGroup> OnRemove { get; set; }

    #endregion

    private Task AddRemovePointToGroup() => Context.Model.SelectedPointInEditor is { } selectedPoint
        ? Context.TogglePointInGroup(Group, selectedPoint)
        : Task.CompletedTask;

    private Task RemovePoint(ConnectionPoint point) =>
        Context.ChangeModel(editor => Group.ConnectedPints.Remove(point));
}
