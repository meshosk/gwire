using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;
using System.Globalization;

namespace Gwire.Components.Renderers;

/// <summary>
/// Draws each cable's number (its index in <see cref="Circuit.Parts"/>, as the MCP tools use it) in a label outlined
/// in the cable color. The page renders it after everything else on the canvas, so the labels are on top, also over
/// the signal ribbons. It is outside the PDF content.
/// </summary>
public partial class CableNumbersRenderer : IDisposable
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    #endregion

    private IEnumerable<(CablePart Cable, int Number)> Cables => Context.State.Circuit.Parts
        .Select((part, index) => (Part: part, Index: index))
        .Where(item => item.Part is CablePart)
        .Select(item => ((CablePart)item.Part, item.Index));

    private readonly HashSet<BaseCircuitPart> observedCables = [];

    protected override void OnParametersSet()
    {
        var cables = Context.State.Circuit.Parts.OfType<CablePart>().ToHashSet<BaseCircuitPart>();
        foreach (var cable in observedCables.Except(cables).ToArray())
        {
            cable.Changed -= HandleChanged;
            observedCables.Remove(cable);
        }
        foreach (var cable in cables.Except(observedCables))
        {
            cable.Changed += HandleChanged;
            observedCables.Add(cable);
        }
    }

    private static int GetLabelWidth(int number) => 20 + 14 * number.ToString(CultureInfo.InvariantCulture).Length;

    private void HandleChanged() => StateHasChanged();

    public void Dispose()
    {
        foreach (var cable in observedCables)
        {
            cable.Changed -= HandleChanged;
        }
    }
}
