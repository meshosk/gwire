using Gwire.Models.Base;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components;

/// <summary>
/// Inputs for the values of one pair (resistance, capacitance, inductance, input impedance), shared by the part editor
/// and the scheme's values dialog. Every input passes its change to <see cref="OnChange"/>, which runs it: the part editor
/// inside one undoable model change, the dialog on its draft.
/// </summary>
public partial class PairValueFields
{
    #region cascade&inject&params

    [Parameter, EditorRequired]
    public ConnectionPair Pair { get; set; } = default!;

    [Parameter, EditorRequired]
    public EventCallback<Action> OnChange { get; set; }

    #endregion

    // Several pairs can be shown at once, so the input ids must not repeat.
    private readonly string idPrefix = $"pair-values-{Guid.NewGuid():N}";
}
