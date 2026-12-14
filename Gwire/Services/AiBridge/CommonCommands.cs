namespace Gwire.Services.AiBridge;

/// <summary>
/// AI bridge tools shared by parts and schemes: list_tags.
/// </summary>
public class CommonCommands : AiCommandsBase
{
    /// <summary>
    /// Registers the shared tools.
    /// </summary>
    public CommonCommands(GwirePartsService parts) : base(parts)
    {
        Command("list_tags", _ => PartsService.Tags);
    }
}
