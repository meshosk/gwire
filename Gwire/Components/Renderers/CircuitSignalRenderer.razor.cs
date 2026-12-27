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
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    [Parameter]
    public bool Enabled { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    #endregion

    private readonly HashSet<BaseCircuitPart> observedParts = [];
    private SignalTraceResult? trace;
    // The hidden parts the current trace was computed with.
    private HashSet<CircuitPart> tracedHiddenParts = [];
    // A part changed while the history was frozen; traced again when it unfreezes.
    private bool traceIsStale;

    /// <summary>
    /// Traces again only when signal mode turns on, parts are added or removed, or the hidden parts change;
    /// changes of the parts themselves (wiring, values, states, positions) come through <see cref="HandleChanged"/>.
    /// </summary>
    protected override void OnInitialized() => Context.History.FrozenChanged += HandleFrozenChanged;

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

    /// <summary>
    /// While the history is frozen (dragging, dialogs) the ribbons are hidden, so a change only marks the trace as stale.
    /// </summary>
    private void HandleChanged()
    {
        if (Context.History.IsFrozen)
        {
            traceIsStale = true;
            return;
        }

        Retrace();
        StateHasChanged();
    }

    private void HandleFrozenChanged()
    {
        if (traceIsStale && !Context.History.IsFrozen && Enabled)
        {
            Retrace();
            StateHasChanged();
        }
    }

    private void Retrace()
    {
        traceIsStale = false;
        tracedHiddenParts = Context.State.HiddenSignalParts.ToHashSet();
        trace = CircuitSignalTracer.TraceWithPoints(Context.State.Circuit, Context.State.HiddenSignalParts);
    }

    public void Dispose()
    {
        Context.History.FrozenChanged -= HandleFrozenChanged;
        foreach (var part in observedParts)
        {
            part.Changed -= HandleChanged;
        }
    }
}
