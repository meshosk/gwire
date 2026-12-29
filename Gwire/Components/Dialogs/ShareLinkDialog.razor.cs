using Microsoft.JSInterop;

namespace Gwire.Components.Dialogs;

/// <summary>
/// Shows a link to copy; it always ends as a cancel.
/// </summary>
public partial class ShareLinkDialog
{
    public string Link { get; set; } = string.Empty;

    private async Task CopyAsync() => await JS.InvokeVoidAsync("navigator.clipboard.writeText", Link);
}
