namespace Gwire.Services.AiBridge;

/// <summary>
/// A command from the AI bridge that cannot be done; the message is returned to the AI as the tool error.
/// </summary>
public class AiBridgeException(string message) : Exception(message);
