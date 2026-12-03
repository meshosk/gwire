using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// Edits electrical pairs while delegating each model change to the part editor's history.
/// </summary>
public partial class PartConnectionPairsEditor
{
    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    /// <summary>
    /// Two-terminal pairs edited here; potentiometers have their own editor.
    /// </summary>
    private IEnumerable<ConnectionPair> Pairs => Context.State.EditedPart.ConnectionPairs.Where(pair => pair is not Potentiometer);

    private ConnectionPair? SelectedPair => Context.State.SelectedPointInEditor is { } point
        ? Pairs.FirstOrDefault(pair => pair.Contains(point))
        : null;

    private Task Edit(Action edit) => Context.Disabled ? Task.CompletedTask : Context.ExecuteEdit.InvokeAsync(edit);
}
