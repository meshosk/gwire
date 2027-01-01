using System.ComponentModel;

namespace Gwire.Services.AiBridge.Models;

/// <summary>A pin of an <see cref="AiPartDefinition"/>.</summary>
public class AiPinDefinition
{
    [Description("Unique pin label, for example \"1\" or \"Hot\".")]
    public string Label { get; set; } = string.Empty;

    [Description("X of the pin in the part.")]
    public float X { get; set; }

    [Description("Y of the pin in the part.")]
    public float Y { get; set; }
}
