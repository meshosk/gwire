using Gwire.Models;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.Renderers;

/// <summary>
/// The circle in the cable color that shows where a bend point would be added.
/// </summary>
public partial class CableBendPreview
{
    #region cascade&inject&params

    /// <summary>
    /// Position on the cable in scheme coordinates.
    /// </summary>
    [Parameter, EditorRequired]
    public Point Position { get; set; }

    [Parameter, EditorRequired]
    public string Color { get; set; } = string.Empty;

    #endregion
}
