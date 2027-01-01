using Gwire.Models;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.Renderers;

/// <summary>
/// The lines of a text inside an SVG text element, which does not break lines itself. All lines together are centered
/// vertically on the position.
/// </summary>
public partial class TextLines
{
    #region cascade&inject&params

    /// <summary>
    /// The text; its lines are separated by <c>\n</c>.
    /// </summary>
    [Parameter, EditorRequired]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Center of the text.
    /// </summary>
    [Parameter, EditorRequired]
    public Point Position { get; set; }

    #endregion

    private string[] Lines => Text.Split('\n');

    /// <summary>
    /// Distance between the lines, for the 15px font of the part texts.
    /// </summary>
    private const float LineHeight = 18;
}
