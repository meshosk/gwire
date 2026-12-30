using Gwire.Models.Base;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Edits the values of pairs (resistance, capacitance, …) and returns the pairs. It changes them while typing, so it gets
/// copies, not the pairs of a part.
/// </summary>
public partial class PartValuesDialog
{
    public IReadOnlyList<ConnectionPair> Pairs { get; set; } = [];

    private bool changed;

    private static string GetTitle(ConnectionPair pair) =>
        string.IsNullOrWhiteSpace(pair.Name) ? pair.TypeName : $"{pair.TypeName} · {pair.Name}";

    private void ChangePair(Action change)
    {
        change();
        changed = true;
    }

    /// <summary>
    /// Returns the pairs; without a change it is a cancel, so nothing gets recorded in the history.
    /// </summary>
    private Task SaveAsync() => changed ? CloseAsync(Pairs) : CancelAsync();
}
