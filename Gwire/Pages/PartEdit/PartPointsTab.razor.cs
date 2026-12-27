using Microsoft.AspNetCore.Components;

namespace Gwire.Pages.PartEdit;

/// <summary>
/// The Points tab of the part editor: the point list, the selected point's detail, pairs, and potentiometers.
/// </summary>
public partial class PartPointsTab
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingPartEditorContext Context { get; set; } = default!;

    #endregion
}
