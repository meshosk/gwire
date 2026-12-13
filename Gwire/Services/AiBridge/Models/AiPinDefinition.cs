using System.ComponentModel;

namespace Gwire.Services.AiBridge.Models;

/// <summary>A pin of an <see cref="AiPartDefinition"/>.</summary>
public class AiPinDefinition
{
    [Description("Unique pin label, for example \"1\", \"Hot\", \"Lug A\".")]
    public string Label { get; set; } = string.Empty;

    [Description("X position of the pin inside the part area.")]
    public float X { get; set; }

    [Description("Y position of the pin inside the part area.")]
    public float Y { get; set; }
}
