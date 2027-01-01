using System.ComponentModel;

namespace Gwire.Services.AiBridge.Models;

/// <summary>A state of an <see cref="AiStateGroupDefinition"/>.</summary>
public class AiStateDefinition
{
    [Description("State label, for example \"Bridge\" or \"Up\".")]
    public string Label { get; set; } = string.Empty;

    [Description("Groups of two or more pin labels connected together in this state.")]
    public List<List<string>> Connections { get; set; } = [];
}
