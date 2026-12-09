namespace Gwire.Models.Signal;

/// <summary>
/// What a coil's signal value at a connection or point means.
/// </summary>
public enum SignalRole
{
    /// <summary>The level of the coil's signal there (on the main path, or anywhere when the loop has no output).</summary>
    Level,

    /// <summary>A side branch: how much the branch lowers the output (level with the branch ÷ without it).</summary>
    Taken,

    /// <summary>The way back to the coil's Ground; it carries no level.</summary>
    Return
}
