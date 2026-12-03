using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

public partial class PartPotentiometersEditor
{
    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    private Potentiometer? SelectedPotentiometer => Context.State.SelectedPointInEditor is { } point
        ? Context.State.EditedPart.ConnectionPairs.OfType<Potentiometer>().FirstOrDefault(potentiometer => potentiometer.Contains(point)) : null;

    private Task Edit(Action edit) => Context.Disabled ? Task.CompletedTask : Context.ExecuteEdit.InvokeAsync(edit);
}
