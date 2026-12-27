using Microsoft.AspNetCore.Components;

namespace Gwire.Components;

/// <summary>Bordered fieldset whose content can be collapsed and expanded from its legend.</summary>
public partial class Fieldset
{
    #region cascade&inject&params

    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>Initial state only; afterwards the fieldset remembers the user's choice.</summary>
    [Parameter]
    public bool Collapsed { get; set; }

    [Parameter]
    public bool Disabled { get; set; }

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    #endregion

    private bool collapsed;

    protected override void OnInitialized() => collapsed = Collapsed;

    private void ToggleCollapsed() => collapsed = !collapsed;
}
