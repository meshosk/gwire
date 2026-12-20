using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Services;
using Gwire.Models.Signal;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.Renderers;

/// <summary>
/// Traces the signal and passes the result to <see cref="SignalRibbons"/>, the child content (as a cascading value)
/// and the point signal popups.
/// </summary>
public partial class CircuitSignalRenderer : IDisposable
{
    private readonly HashSet<BaseCircuitPart> observedParts = [];
    private SignalTraceResult? trace;
    // The hidden parts the current trace was computed with.
    private HashSet<CircuitPart> tracedHiddenParts = [];

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter]
    public bool Enabled { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    /// <summary>
    /// Traces again only when signal mode turns on, parts are added or removed, or the hidden parts change;
    /// changes of the parts themselves (wiring, values, states, positions) come through <see cref="HandleChanged"/>.
    /// </summary>
    protected override void OnParametersSet()
    {
        var parts = Enabled ? Context.State.Circuit.Parts.ToHashSet() : new HashSet<BaseCircuitPart>();
        var partsChanged = false;
        foreach (var part in observedParts.Except(parts).ToArray())
        {
            part.Changed -= HandleChanged;
            observedParts.Remove(part);
            partsChanged = true;
        }
        foreach (var part in parts.Except(observedParts))
        {
            part.Changed += HandleChanged;
            observedParts.Add(part);
            partsChanged = true;
        }

        if (!Enabled)
        {
            trace = null;
        }
        else if (trace is null || partsChanged || !tracedHiddenParts.SetEquals(Context.State.HiddenSignalParts))
        {
            Retrace();
        }
    }

    private void HandleChanged()
    {
        Retrace();
        StateHasChanged();
    }

    private void Retrace()
    {
        tracedHiddenParts = Context.State.HiddenSignalParts.ToHashSet();
        trace = CircuitSignalTracer.TraceWithPoints(Context.State.Circuit, Context.State.HiddenSignalParts);
    }

    public void Dispose()
    {
        foreach (var part in observedParts)
        {
            part.Changed -= HandleChanged;
        }
    }
}
