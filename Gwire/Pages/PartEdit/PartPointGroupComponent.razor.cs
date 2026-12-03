using Gwire.Models;
using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

public partial class PartPointGroupComponent
{
    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    [Parameter, EditorRequired]
    public ConnectionGroup Group { get; set; } = default!;

    [Parameter]
    public EventCallback<ConnectionGroup> OnRemove { get; set; }

    private async Task AddRemovePointToGroup()
    {
        if (Context.State.SelectedPointInEditor is not { } selectedPoint)
        {
            return;
        }

        await Context.ExecuteEdit.InvokeAsync(() =>
        {
            if (!Group.ConnectedPints.Remove(selectedPoint))
            {
                Group.ConnectedPints.Add(selectedPoint);
            }
        });
    }

    private Task RemovePoint(ConnectionPoint point) => Context.ExecuteEdit.InvokeAsync(() => Group.ConnectedPints.Remove(point));
}
