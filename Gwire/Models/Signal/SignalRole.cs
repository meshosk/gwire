namespace Gwire.Models.Signal;

/// <summary>
/// What a coil's signal value at a connection or point means.
/// </summary>
public enum SignalRole
{
    /// <summary>The level of the coil's signal there (on the main path, or anywhere when the loop has no output).</summary>
    Level,

    /// <summary>
    /// A side branch: the level of the signal it diverts, the part of the output that is missing because of it
    /// (1 - output with the branch ÷ without it).
    /// </summary>
    Diverted,

    /// <summary>The way back to the coil's Ground; it carries the sum of what flows into it.</summary>
    Return
}
