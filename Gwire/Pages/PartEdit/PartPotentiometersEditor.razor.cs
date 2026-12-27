using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

public partial class PartPotentiometersEditor
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    #endregion

    private Potentiometer? SelectedPotentiometer => Context.Model.SelectedPointInEditor is { } point
        ? Context.Model.EditedPart.ConnectionPairs.OfType<Potentiometer>().FirstOrDefault(potentiometer => potentiometer.Contains(point)) : null;
}
