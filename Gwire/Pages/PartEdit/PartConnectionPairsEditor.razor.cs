using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// Edits the selected coil, resistor, capacitor, or output pair; every change is one undoable <see cref="CascadingPartEditorContext.ChangeModel"/>.
/// </summary>
public partial class PartConnectionPairsEditor
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    #endregion

    /// <summary>
    /// Two-terminal pairs edited here; potentiometers have their own editor.
    /// </summary>
    private IEnumerable<ConnectionPair> Pairs => Context.Model.EditedPart.ConnectionPairs.Where(pair => pair is not Potentiometer);

    private ConnectionPair? SelectedPair => Context.Model.SelectedPointInEditor is { } point
        ? Pairs.FirstOrDefault(pair => pair.Contains(point))
        : null;
}
