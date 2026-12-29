using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

/// <summary>
/// Cable mode: the first click starts a cable, the second one finishes it and adds it to the scheme as one undoable action.
/// Each end connects to the nearest part point, or stays free when none is close. Draws the unfinished cable and highlights
/// the point the next click connects to. The pointer and the keys come from <c>cable-drawing.js</c>.
/// </summary>
public partial class CableDrawingRenderer : IAsyncDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    #endregion

    /// <summary>
    /// The highlighted part point the next click connects to.
    /// </summary>
    private ConnectionPoint? target;

    /// <summary>
    /// The part point the start of the drawn cable connects to; null when it is free.
    /// </summary>
    private ConnectionPoint? startTarget;

    private DotNetObjectReference<CableDrawingRenderer>? receiver;
    private IJSObjectReference? subscription;

    /// <summary>
    /// Cancels the unfinished cable when cable mode is turned off.
    /// </summary>
    protected override void OnParametersSet()
    {
        if (!Context.State.CableModeEnabled)
        {
            CancelDrawing();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            receiver = DotNetObjectReference.Create(this);
            subscription = await JS.InvokeAsync<IJSObjectReference>("gwire.attachCableDrawing", Context.EditorElement, receiver);
        }
    }

    /// <summary>
    /// Highlights the part point nearest to the pointer and moves the loose end of the drawn cable to it, or to the pointer.
    /// </summary>
    [JSInvokable]
    public void MovePointer(float x, float y)
    {
        var cable = Context.DrawnCable;
        if (cable is null && Context.History.IsFrozen)
        {
            return;
        }

        var previousTarget = target;
        var position = new Point(x, y);
        target = Context.FindNearestPartPoint(position);
        if (cable is not null)
        {
            cable.Points[1].LocalPosition = target?.GetSchemePosition() ?? position;
        }
        if (cable is not null || !ReferenceEquals(previousTarget, target))
        {
            StateHasChanged();
        }
    }

    /// <summary>
    /// Starts a cable at the pointer, or finishes the drawn one there.
    /// </summary>
    [JSInvokable]
    public void Click(float x, float y)
    {
        if (Context.DrawnCable is null && Context.History.IsFrozen)
        {
            return;
        }

        MovePointer(x, y);
        if (Context.DrawnCable is { } cable)
        {
            FinishCable(cable);
        }
        else
        {
            StartCable(target?.GetSchemePosition() ?? new Point(x, y));
        }
        StateHasChanged();
    }

    /// <summary>
    /// Drops the drawn cable and the highlight.
    /// </summary>
    /// <returns>True when a cable was being drawn.</returns>
    [JSInvokable]
    public bool CancelDrawing()
    {
        target = null;
        startTarget = null;
        var wasDrawing = Context.DrawnCable is not null;
        if (wasDrawing)
        {
            Context.DrawnCable = null;
            Context.History.Unfreeze();
        }
        StateHasChanged();
        return wasDrawing;
    }

    /// <summary>
    /// Turns cable mode on or off with the C key; not during another edit, such as dragging a part.
    /// </summary>
    [JSInvokable]
    public Task ToggleCableMode() => Context.DrawnCable is null && Context.History.IsFrozen
        ? Task.CompletedTask
        : Context.ToggleCableMode();

    private void StartCable(Point position)
    {
        var cable = new CablePart { Name = $"Cable {Context.State.Circuit.Parts.OfType<CablePart>().Count() + 1}" };
        cable.Points[0].LocalPosition = position;
        cable.Points[1].LocalPosition = position;
        startTarget = target;
        Context.DrawnCable = cable;
        Context.History.Freeze();
    }

    /// <summary>
    /// Connects the ends and adds the cable to the scheme. A click where the cable starts is ignored, because the cable would
    /// have no length.
    /// </summary>
    private void FinishCable(CablePart cable)
    {
        var start = cable.Points[0].LocalPosition;
        var end = cable.Points[1].LocalPosition;
        if (MathF.Abs(end.X - start.X) < 5 && MathF.Abs(end.Y - start.Y) < 5)
        {
            return;
        }

        try
        {
            if (startTarget is not null)
            {
                cable.Points[0].Connect(startTarget);
            }
            if (target is not null)
            {
                cable.Points[1].Connect(target);
            }
            var action = new AddPartAction(Context.State.Circuit, Context.State, cable);
            action.Redo();
            Context.History.addRedoAction(action);
        }
        finally
        {
            CancelDrawing();
        }
    }

    /// <summary>
    /// Cancels an unfinished cable, so the history does not stay frozen, and detaches the pointer and key handlers.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        CancelDrawing();
        if (subscription is not null)
        {
            await subscription.InvokeVoidAsync("detach");
            await subscription.DisposeAsync();
        }
        receiver?.Dispose();
    }
}
