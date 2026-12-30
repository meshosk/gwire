using Gwire.Models;
using Gwire.Pages;
using Gwire.UndoRedo.Actions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Gwire.Components.Renderers;

/// <summary>
/// The rotation handle of the selected part: a line from its center past its top edge with a ball at the end. Dragging the
/// ball rotates the part around its center in whole degrees, as one undoable action. Turns with the part.
/// </summary>
public partial class PartRotationHandle : IDisposable
{
    #region cascade&inject&params

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    /// <summary>
    /// The rotated part.
    /// </summary>
    [Parameter, EditorRequired]
    public CircuitPart Part { get; set; } = default!;

    #endregion

    /// <summary>
    /// Distance of the ball from the center of the part: 40 units past the top edge.
    /// </summary>
    private float HandleDistance => Part.Height / 2f + 40;

    private string Transform
    {
        get
        {
            var center = Part.GetCenter();
            return FormattableString.Invariant($"translate({center.X} {center.Y}) rotate({Part.SchemeRotation})");
        }
    }

    /// <summary>
    /// The angle snaps to a multiple of 90 degrees when it is at most this many degrees from it.
    /// </summary>
    private const int SnapDegrees = 3;

    private ElementReference element;

    /// <summary>
    /// The pointer that rotates the part; null when none does.
    /// </summary>
    private long? pointerId;

    /// <summary>
    /// Pointer position in client coordinates when the rotation started.
    /// </summary>
    private Point startClient;

    /// <summary>
    /// Position of the ball relative to the center of the part when the rotation started.
    /// </summary>
    private Point startHandle;

    private int startRotation;

    /// <summary>
    /// Set once the pointer moves more than 2 px, so a click does not change the angle.
    /// </summary>
    private bool wasDragged;

    /// <summary>
    /// Moves the <c>Changed</c> subscription to the new part when the parameter changes.
    /// </summary>
    public override async Task SetParametersAsync(ParameterView parameters)
    {
        var previousPart = Part;
        await base.SetParametersAsync(parameters);

        if (!ReferenceEquals(previousPart, Part))
        {
            if (previousPart is not null)
            {
                previousPart.Changed -= StateHasChanged;
            }
            Part.Changed += StateHasChanged;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await JS.InvokeVoidAsync("gwire.enablePointerCapture", element);
        }
    }

    private void StartRotation(PointerEventArgs args)
    {
        if (args.Button != 0 || !args.IsPrimary || pointerId is not null || Context.History.IsFrozen)
        {
            return;
        }

        pointerId = args.PointerId;
        wasDragged = false;
        startClient = new Point(args);
        startRotation = Part.SchemeRotation;
        var (sin, cos) = MathF.SinCos(startRotation * MathF.PI / 180);
        startHandle = new Point(HandleDistance * sin, -HandleDistance * cos);
        Context.History.Freeze();
    }

    /// <summary>
    /// Turns the part so the ball points to the pointer, without recording an undoable action yet.
    /// </summary>
    private void Rotate(PointerEventArgs args)
    {
        if (pointerId != args.PointerId)
        {
            return;
        }

        var deltaX = (float)args.ClientX - startClient.X;
        var deltaY = (float)args.ClientY - startClient.Y;
        wasDragged |= MathF.Abs(deltaX) > 2 || MathF.Abs(deltaY) > 2;
        if (!wasDragged)
        {
            return;
        }

        var x = startHandle.X + deltaX / Context.State.Zoom;
        var y = startHandle.Y + deltaY / Context.State.Zoom;
        // 0 degrees is up and the angle grows clockwise.
        var degrees = (int)MathF.Round(MathF.Atan2(x, -y) * 180 / MathF.PI);
        var rightAngle = (int)MathF.Round(degrees / 90f) * 90;
        Part.RotateTo(Math.Abs(degrees - rightAngle) <= SnapDegrees ? rightAngle : degrees);
    }

    /// <summary>
    /// Finishes the rotation and records it as one undoable action.
    /// </summary>
    private void EndRotation(PointerEventArgs args)
    {
        if (pointerId != args.PointerId)
        {
            return;
        }

        Rotate(args);
        if (Part.SchemeRotation != startRotation)
        {
            Context.History.addRedoAction(new RotatePartAction(Part, startRotation, Part.SchemeRotation));
        }
        pointerId = null;
        Context.History.Unfreeze();
    }

    /// <summary>
    /// Returns the part to the angle before the rotation when the browser cancels its pointer.
    /// </summary>
    private void CancelRotation(PointerEventArgs args)
    {
        if (pointerId == args.PointerId)
        {
            RollBackRotation();
        }
    }

    private void RollBackRotation()
    {
        Part.RotateTo(startRotation);
        pointerId = null;
        Context.History.Unfreeze();
    }

    /// <summary>
    /// Unsubscribes from the part and rolls back a rotation still in progress, so the history does not stay frozen.
    /// </summary>
    public void Dispose()
    {
        Part.Changed -= StateHasChanged;
        if (pointerId is not null)
        {
            RollBackRotation();
        }
    }
}
