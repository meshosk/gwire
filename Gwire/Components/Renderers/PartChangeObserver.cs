using Gwire.Models.Base;

namespace Gwire.Components.Renderers;

/// <summary>
/// Calls <paramref name="changed"/> when any of the observed parts raises its <c>Changed</c> event.
/// </summary>
public class PartChangeObserver(Action changed) : IDisposable
{
    private HashSet<BaseCircuitPart> parts = [];

    /// <summary>
    /// Replaces the observed parts.
    /// </summary>
    /// <returns>True when the observed parts changed.</returns>
    public bool Observe(IEnumerable<BaseCircuitPart> newParts)
    {
        var current = newParts.ToHashSet();
        if (parts.SetEquals(current))
        {
            return false;
        }

        foreach (var part in parts)
        {
            part.Changed -= changed;
        }
        foreach (var part in current)
        {
            part.Changed += changed;
        }
        parts = current;
        return true;
    }

    public void Dispose() => Observe([]);
}
