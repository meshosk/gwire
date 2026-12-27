using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.Toolbars;

/// <summary>
/// The links shared by the editor toolbars: help, GitHub repository, and project support.
/// </summary>
public partial class ToolbarLinks
{
    #region cascade&inject&params

    /// <summary>
    /// Extra CSS classes of the first link, for example its margin in the toolbar.
    /// </summary>
    [Parameter]
    public string? Class { get; set; }

    #endregion
}
