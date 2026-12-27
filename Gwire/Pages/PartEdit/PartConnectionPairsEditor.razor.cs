using Gwire.Models;
using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// Edits the selected coil, resistor, capacitor, potentiometer, or output pair; every change is one undoable <see cref="CascadingPartEditorContext.ChangeModel"/>.
/// </summary>
public partial class PartConnectionPairsEditor
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    #endregion

    private ConnectionPair? SelectedPair => Context.Model.SelectedPointInEditor is { } point
        ? Context.Model.EditedPart.ConnectionPairs.FirstOrDefault(pair => pair.Contains(point))
        : null;
}
