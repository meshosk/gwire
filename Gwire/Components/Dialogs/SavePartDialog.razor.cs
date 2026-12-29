namespace Gwire.Components.Dialogs;

/// <summary>
/// Asks for the name a part will be saved under and returns it.
/// </summary>
public partial class SavePartDialog
{
    public string PartName { get; set; } = string.Empty;

    protected override string ModulePath => "./js/part-text-modal.js";
}
