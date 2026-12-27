using Gwire.Models;
using Gwire.Pages.PartEdit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using System.Text;

namespace Gwire.Components;

/// <summary>
/// The part editor canvas: grid, SVG background, and the crop rectangle (the part's size and the background position).
/// Moving and resizing the crop rectangle changes only a preview; the edited part changes once, on pointer up,
/// through <see cref="CascadingPartEditorContext.ChangeModel"/>. Pointer cancel drops the preview.
/// </summary>
public partial class PartSvgBackground
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    #endregion

    private CircuitPart Part => Context.Model.EditedPart;

    /// <summary>Drawn background position: the preview while dragging, otherwise the part's value.</summary>
    private Point SvgPosition => previewPosition ?? Part.SvgLocalPosition;

    /// <summary>Drawn width: the preview while resizing, otherwise the part's value.</summary>
    private int Width => previewWidth ?? Part.Width;

    /// <summary>Drawn height: the preview while resizing, otherwise the part's value.</summary>
    private int Height => previewHeight ?? Part.Height;

    private string CropTransform => FormattableString.Invariant($"translate({SvgPosition.X} {SvgPosition.Y})");

    private bool IsBackgroundInteractionActive =>
        isDragging || resizeDirection != Enums.PartSvgBackground.ResizeDirection.None;

    private string? ImageSource => string.IsNullOrWhiteSpace(Part.SvgMarkup)
        ? null
        : $"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(Part.SvgMarkup))}";

    private bool isDragging;
    private Point dragOffset;
    private Enums.PartSvgBackground.ResizeDirection resizeDirection;
    private Point resizeStartClient;
    private Point? previewPosition;
    private int? previewWidth;
    private int? previewHeight;

    private void StartDrag(PointerEventArgs eventArgs)
    {
        ResetPreview();
        isDragging = true;
        var pointer = new Point(eventArgs);
        dragOffset = new Point(pointer.X - Part.SvgLocalPosition.X, pointer.Y - Part.SvgLocalPosition.Y);
    }

    private void StartResize(Enums.PartSvgBackground.ResizeDirection direction, PointerEventArgs eventArgs)
    {
        ResetPreview();
        resizeDirection = direction;
        resizeStartClient = new Point(eventArgs);
    }

    private void HandlePointerMove(PointerEventArgs eventArgs)
    {
        if (resizeDirection != Enums.PartSvgBackground.ResizeDirection.None)
        {
            var pointer = new Point(eventArgs);
            if (resizeDirection is Enums.PartSvgBackground.ResizeDirection.Right or Enums.PartSvgBackground.ResizeDirection.Corner)
            {
                previewWidth = Math.Max(1, Part.Width + (int)MathF.Round(pointer.X - resizeStartClient.X));
            }

            if (resizeDirection is Enums.PartSvgBackground.ResizeDirection.Bottom or Enums.PartSvgBackground.ResizeDirection.Corner)
            {
                previewHeight = Math.Max(1, Part.Height + (int)MathF.Round(pointer.Y - resizeStartClient.Y));
            }
            return;
        }

        if (isDragging)
        {
            var pointer = new Point(eventArgs);
            previewPosition = new Point(pointer.X - dragOffset.X, pointer.Y - dragOffset.Y);
        }
    }

    /// <summary>
    /// Writes the previewed position and size to the edited part as one undoable change.
    /// </summary>
    private Task HandlePointerUp(PointerEventArgs eventArgs)
    {
        if (!IsBackgroundInteractionActive)
        {
            return Task.CompletedTask;
        }

        var position = SvgPosition;
        var width = Width;
        var height = Height;
        ResetPreview();
        return Context.ChangeModel(editor =>
        {
            editor.EditedPart.SvgLocalPosition = position;
            editor.EditedPart.Width = width;
            editor.EditedPart.Height = height;
        });
    }

    private void HandlePointerCancel(PointerEventArgs eventArgs) => ResetPreview();

    private void ResetPreview()
    {
        isDragging = false;
        resizeDirection = Enums.PartSvgBackground.ResizeDirection.None;
        previewPosition = null;
        previewWidth = null;
        previewHeight = null;
    }
}
