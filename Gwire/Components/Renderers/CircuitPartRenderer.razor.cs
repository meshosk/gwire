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

public partial class CircuitPartRenderer : ComponentBase, IDisposable
{
    private ElementReference element;
    private readonly string elementReferenceId = $"part-{Guid.NewGuid():N}";
    private bool wasDragged;
    private long? dragPointerId;
    private Point dragStartClient;
    protected Point dragStartPart;
    // The markup SvgImageSource was encoded from.
    private string? encodedSvgMarkup;
    private string? svgImageSource;

#region Injects & prams
        [Inject]
        private IJSRuntime JS { get; set; } = default!;
    
        [CascadingParameter]
        protected CascadingSchemeEditorContext Context { get; set; } = default!;

        [Parameter]
        public EventCallback OnDelete { get; set; }

        [Parameter]
        public EventCallback OnDuplicate { get; set; }

        [Parameter]
        public bool IsSelected { get; set; }
    
        [Parameter]
        public EventCallback<bool> IsSelectedChanged { get; set; }
    
        [Parameter, EditorRequired]
        public CircuitPart CircuitPart { get; set; } = default!;
#endregion

    [Parameter]
    public EventCallback<CircuitPart> OnEditText { get; set; }

    [Parameter]
    public EventCallback<CircuitPart> OnEditValues { get; set; }

    protected virtual bool UsesPointRenderer => true;

    protected virtual Point PartPosition => CircuitPart.SchemePosition;

    private string PartTransform => FormattableString.Invariant($"translate({PartPosition.X} {PartPosition.Y})");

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

    protected virtual bool HasDragChanges => !dragStartPart.Equals(PartPosition);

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

    private Task SelectContextTarget() => Context.History.IsFrozen || IsSelected
        ? Task.CompletedTask
        : IsSelectedChanged.InvokeAsync(true);

    private Task Select()
    {
        var select = !wasDragged && !IsSelected;
        wasDragged = false;
        return select ? IsSelectedChanged.InvokeAsync(true) : Task.CompletedTask;
    }

    private void HandleChanged() => StateHasChanged();

    private void SetActiveState(PartStateGroup group, PartState state)
    {
        if (!ReferenceEquals(group.ActiveState, state))
        {
            Context.ExecuteAction(new ChangePartStateAction(CircuitPart, group, state));
        }
    }

    private void SetPotentiometerPosition(Potentiometer potentiometer, int position)
    {
        if (potentiometer.Position == position || !Potentiometer.Positions.Contains(position))
        {
            return;
        }
        Context.ExecuteAction(new ChangePotentiometerPositionAction(CircuitPart, potentiometer, position));
    }

    private void ChangeSignalColor(CoilPair coil, string? color)
    {
        if (string.IsNullOrEmpty(color) || color == coil.Color)
        {
            return;
        }

        Context.ExecuteAction(new ChangeCoilColorAction(CircuitPart, coil, coil.Color, color));
    }

    private Task ToggleSignal() => Context.ChangeState(state =>
    {
        if (!state.HiddenSignalParts.Remove(CircuitPart))
        {
            state.HiddenSignalParts.Add(CircuitPart);
        }
    });


#region Dragging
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

    private void CancelDrag(PointerEventArgs eventArgs)
    {
        if (dragPointerId == eventArgs.PointerId)
        {
            CreateMoveAction().Undo();
            ResetDrag();
        }
    }
    protected virtual void OnDragStarted() { }
    protected virtual void OnDragMoved() { }
    protected virtual void OnDragEnding() { }
    protected virtual void OnDragReset() { }

    protected virtual IUndoableAction CreateMoveAction() =>
        new MovePartAction(CircuitPart, dragStartPart, CircuitPart.SchemePosition.Copy());

    private void ResetDrag()
    {
        OnDragReset();
        dragPointerId = null;
        Context.History.Unfreeze();
    }
#endregion

    public virtual void Dispose()
    {
        CircuitPart.Changed -= HandleChanged;
        if (dragPointerId is { } pointerId)
        {
            CancelDrag(new PointerEventArgs { PointerId = pointerId });
        }
    }
}
