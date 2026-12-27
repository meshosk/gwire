using Gwire.Models;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.SvgMenu;

public partial class SvgContextMenuItem
{
    #region cascade&inject&params

    [CascadingParameter]
    private SvgContextMenu Menu { get; set; } = default!;

    [Parameter, EditorRequired]
    public RenderFragment ChildContent { get; set; } = default!;

    [Parameter]
    public EventCallback<Point> OnClick { get; set; }

    [Parameter]
    public bool Disabled { get; set; }

    [Parameter]
    public Func<Point, bool>? CanExecute { get; set; }

    [Parameter]
    public bool? IsChecked { get; set; }

    #endregion

    private bool CanRun => Menu.IsOpen && !Disabled && (CanExecute?.Invoke(Menu.menuOpenPosition) ?? true);

    private Task ExecuteAsync() => CanRun ? Menu.ExecuteAsync(OnClick) : Task.CompletedTask;
}
