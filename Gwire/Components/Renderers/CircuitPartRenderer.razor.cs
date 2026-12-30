using Gwire.Models;
using Gwire.Models.Base;
using Gwire.UndoRedo;
using Gwire.UndoRedo.Actions;
using Gwire.Models.Pairs;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using System.Text;

namespace Gwire.Components.Renderers;

/// <summary>
/// Draws one part of the scheme (artwork, texts, connection points), moves it by dragging, and offers its context menu:
/// potentiometer positions, states, signal colors, texts and values, save locally, duplicate, delete. Renders again when
/// the part reports a change. <see cref="CircuitTerminalRenderer"/> changes the dragging for the terminals of the measurement pair.
/// </summary>
public partial class CircuitPartRenderer : ComponentBase, IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    protected CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// Raised by Delete in the context menu; without a handler the item is not shown.
    /// </summary>
    [Parameter]
    public EventCallback OnDelete { get; set; }

    /// <summary>
    /// Raised by Duplicate in the context menu; without a handler the item is not shown.
    /// </summary>
    [Parameter]
    public EventCallback OnDuplicate { get; set; }

    /// <summary>
    /// Whether the part is selected; a selected part has an outline.
    /// </summary>
    [Parameter]
    public bool IsSelected { get; set; }

    /// <summary>
    /// Raised with true when the user selects the part by a click or by opening its context menu.
    /// </summary>
    [Parameter]
    public EventCallback<bool> IsSelectedChanged { get; set; }

    /// <summary>
    /// The drawn part.
    /// </summary>
    [Parameter, EditorRequired]
    public CircuitPart CircuitPart { get; set; } = default!;

    /// <summary>
    /// Raised by "Edit text…"; the item is shown only for a part with a custom text and when there is a handler.
    /// </summary>
    [Parameter]
    public EventCallback<CircuitPart> OnEditText { get; set; }

    /// <summary>
    /// Raised by "Edit values…"; the item is shown only for a part with connection pairs and when there is a handler.
    /// </summary>
    [Parameter]
    public EventCallback<CircuitPart> OnEditValues { get; set; }

    /// <summary>
    /// Raised by "Rotate…"; without a handler the item is not shown.
    /// </summary>
    [Parameter]
    public EventCallback<CircuitPart> OnRotate { get; set; }

    /// <summary>
    /// Raised by "Save part locally…"; without a handler the item is not shown.
    /// </summary>
    [Parameter]
    public EventCallback<CircuitPart> OnSaveLocally { get; set; }

    #endregion

    /// <summary>
    /// Whether the points are drawn by <see cref="ConnectionPointRenderer"/>; otherwise they are plain circles without interaction.
    /// </summary>
    protected virtual bool UsesPointRenderer => true;

    /// <summary>
    /// Position of the part in the scheme, where it is drawn and where a drag starts.
    /// </summary>
    protected virtual Point PartPosition => CircuitPart.SchemePosition;

    private string PartTransform => FormattableString.Invariant(
        $"translate({PartPosition.X} {PartPosition.Y}) rotate({CircuitPart.SchemeRotation} {CircuitPart.SvgLocalPosition.X + CircuitPart.Width / 2f} {CircuitPart.SvgLocalPosition.Y + CircuitPart.Height / 2f})");

    /// <summary>
    /// The SVG artwork as a data URL, encoded again only when <see cref="CircuitPart.SvgMarkup"/> changes, not on every render.
    /// </summary>
    private string? SvgImageSource
    {
        get
        {
            if (!ReferenceEquals(encodedSvgMarkup, CircuitPart.SvgMarkup))
            {
                encodedSvgMarkup = CircuitPart.SvgMarkup;
                svgImageSource = string.IsNullOrWhiteSpace(encodedSvgMarkup)
                    ? null
                    : $"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(encodedSvgMarkup))}";
            }
            return svgImageSource;
        }
    }

    /// <summary>
    /// Whether the finished drag changed anything and is recorded as an undoable action.
    /// </summary>
    protected virtual bool HasDragChanges => !dragStartPart.Equals(PartPosition);

    private ElementReference element;
    private readonly string elementReferenceId = $"part-{Guid.NewGuid():N}";

    /// <summary>
    /// Set once the pointer moves more than 2 px, so the click that ends a drag does not select the part.
    /// </summary>
    private bool wasDragged;

    private long? dragPointerId;

    /// <summary>
    /// Pointer position in client coordinates when the drag started.
    /// </summary>
    private Point dragStartClient;

    /// <summary>
    /// Position of the part when the drag started.
    /// </summary>
    protected Point dragStartPart;

    // The markup SvgImageSource was encoded from.
    private string? encodedSvgMarkup;
    private string? svgImageSource;

    /// <summary>
    /// Moves the <c>Changed</c> subscription to the new part when the parameter changes.
    /// </summary>
    public override async Task SetParametersAsync(ParameterView parameters)
    {
        var previousCircuitPart = CircuitPart;
        await base.SetParametersAsync(parameters);

        if (!ReferenceEquals(previousCircuitPart, CircuitPart))
        {
            if (previousCircuitPart is not null)
            {
                previousCircuitPart.Changed -= HandleChanged;
            }
            CircuitPart.Changed += HandleChanged;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("gwire.enablePointerCapture", element);
        }
    }

    /// <summary>
    /// Selects the part when its context menu opens, unless the history is frozen.
    /// </summary>
    private Task SelectContextTarget() => Context.History.IsFrozen || IsSelected
        ? Task.CompletedTask
        : IsSelectedChanged.InvokeAsync(true);

    /// <summary>
    /// Selects the part on a click, but not on the click that ends a drag.
    /// </summary>
    private Task Select()
    {
        var select = !wasDragged && !IsSelected;
        wasDragged = false;
        return select ? IsSelectedChanged.InvokeAsync(true) : Task.CompletedTask;
    }

    private void HandleChanged() => StateHasChanged();

    /// <summary>
    /// Keeps a text at the local position horizontal when the part is rotated.
    /// </summary>
    private string GetTextTransform(Point position) =>
        FormattableString.Invariant($"rotate({-CircuitPart.SchemeRotation} {position.X} {position.Y})");

    /// <summary>
    /// Switches the state group to the state as one undoable action.
    /// </summary>
    private void SetActiveState(PartStateGroup group, PartState state)
    {
        if (!ReferenceEquals(group.ActiveState, state))
        {
            Context.ExecuteAction(new ChangePartStateAction(CircuitPart, group, state));
        }
    }

    /// <summary>
    /// Turns the potentiometer to one of <see cref="Potentiometer.Positions"/> (percent) as one undoable action.
    /// </summary>
    private void SetPotentiometerPosition(Potentiometer potentiometer, int position)
    {
        if (potentiometer.Position == position || !Potentiometer.Positions.Contains(position))
        {
            return;
        }
        Context.ExecuteAction(new ChangePotentiometerPositionAction(CircuitPart, potentiometer, position));
    }

    /// <summary>
    /// Changes the signal color of the coil as one undoable action.
    /// </summary>
    private void ChangeSignalColor(CoilPair coil, string? color)
    {
        if (string.IsNullOrEmpty(color) || color == coil.Color)
        {
            return;
        }

        Context.ExecuteAction(new ChangeCoilColorAction(CircuitPart, coil, coil.Color, color));
    }

    /// <summary>
    /// Shows or hides the signal of the part's coils in signal mode. This is editor state, not an undoable edit.
    /// </summary>
    private Task ToggleSignal() => Context.ChangeState(state =>
    {
        if (!state.HiddenSignalParts.Remove(CircuitPart))
        {
            state.HiddenSignalParts.Add(CircuitPart);
        }
    });

#region Dragging
        /// <summary>
        /// Starts dragging the part and freezes the history until the drag ends.
        /// </summary>
        private void StartDrag(PointerEventArgs eventArgs)
    {
        if (eventArgs.Button != 0 || !eventArgs.IsPrimary || dragPointerId is not null || Context.History.IsFrozen)
        {
            return;
        }

        dragPointerId = eventArgs.PointerId;
        wasDragged = false;
        dragStartClient = new Point(eventArgs);
        dragStartPart = PartPosition.Copy();
        Context.History.Freeze();
        OnDragStarted();
    }
        /// <summary>
        /// Moves the part with the pointer, without recording an undoable action yet.
        /// </summary>
        private void MoveDraggedPart(PointerEventArgs eventArgs)
        {
            if (dragPointerId != eventArgs.PointerId)
            {
                return;
            }
    
            var pointer = new Point(eventArgs);
            wasDragged |= MathF.Abs(pointer.X - dragStartClient.X) > 2 ||
                MathF.Abs(pointer.Y - dragStartClient.Y) > 2;
            // A click (under 2 px) does not move the part: MoveTo notifies the part and its cables, and the signal is traced again.
            if (wasDragged)
            {
                CircuitPart.MoveTo(new Point(dragStartPart.X + (pointer.X - dragStartClient.X) / Context.State.Zoom,
                    dragStartPart.Y + (pointer.Y - dragStartClient.Y) / Context.State.Zoom));
            }
            OnDragMoved();
        }
    /// <summary>
    /// Finishes the drag and records the whole move as one undoable action.
    /// </summary>
    private void EndDrag(PointerEventArgs eventArgs)
    {
        if (dragPointerId != eventArgs.PointerId)
        {
            return;
        }

        MoveDraggedPart(eventArgs);
        OnDragEnding();
        if (HasDragChanges)
        {
            Context.History.addRedoAction(CreateMoveAction());
        }
        ResetDrag();
    }

    /// <summary>
    /// Cancels the drag and returns the part to where it started.
    /// </summary>
    private void CancelDrag(PointerEventArgs eventArgs)
    {
        if (dragPointerId == eventArgs.PointerId)
        {
            CreateMoveAction().Undo();
            ResetDrag();
        }
    }

    /// <summary>
    /// Called when a drag starts, after the start position is stored.
    /// </summary>
    protected virtual void OnDragStarted() { }

    /// <summary>
    /// Called after every pointer move of a drag.
    /// </summary>
    protected virtual void OnDragMoved() { }

    /// <summary>
    /// Called at the end of a drag, before <see cref="HasDragChanges"/> is checked and the action is recorded.
    /// </summary>
    protected virtual void OnDragEnding() { }

    /// <summary>
    /// Called when a finished or canceled drag is cleaned up.
    /// </summary>
    protected virtual void OnDragReset() { }

    /// <summary>
    /// The undoable action for the move; also used to roll back a canceled drag.
    /// </summary>
    protected virtual IUndoableAction CreateMoveAction() =>
        new MovePartAction(CircuitPart, dragStartPart, CircuitPart.SchemePosition.Copy());

    /// <summary>
    /// Clears the drag state and unfreezes the history.
    /// </summary>
    private void ResetDrag()
    {
        OnDragReset();
        dragPointerId = null;
        Context.History.Unfreeze();
    }
#endregion

    /// <summary>
    /// Unsubscribes from the part and cancels a drag still in progress, so the history does not stay frozen.
    /// </summary>
    public virtual void Dispose()
    {
        CircuitPart.Changed -= HandleChanged;
        if (dragPointerId is { } pointerId)
        {
            CancelDrag(new PointerEventArgs { PointerId = pointerId });
        }
    }
}
