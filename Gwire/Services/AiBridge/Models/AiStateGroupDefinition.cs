using System.ComponentModel;

namespace Gwire.Services.AiBridge.Models;

/// <summary>A group of states of an <see cref="AiPartDefinition"/>.</summary>
public class AiStateGroupDefinition
{
    [Description("Group label, for example \"Position\" or \"Push-pull\".")]
    public string Label { get; set; } = "State";

    [Description("States of the group. The first state is active when the part is placed.")]
    public List<AiStateDefinition> States { get; set; } = [];
}
