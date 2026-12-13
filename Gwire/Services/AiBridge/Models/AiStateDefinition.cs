using System.ComponentModel;

namespace Gwire.Services.AiBridge.Models;

/// <summary>A state of an <see cref="AiStateGroupDefinition"/>.</summary>
public class AiStateDefinition
{
    [Description("State label, for example \"Bridge\", \"Up\", \"Position 1\".")]
    public string Label { get; set; } = string.Empty;

    [Description("Groups of pin labels connected together while this state is active; each group has at least two pins.")]
    public List<List<string>> Connections { get; set; } = [];
}
