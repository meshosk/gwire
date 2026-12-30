using Gwire.Models;
using Gwire.Models.Base;
using Gwire.Models.Pairs;
using Gwire.Pages;
using Microsoft.AspNetCore.Components;

namespace Gwire.Components.Renderers;

/// <summary>
/// Draws the path of each measurement pair (<see cref="SourceGroundPair"/>): every connection reachable from the power source
/// and, on top in the inverted color, the connections between the power source and the ground. Hidden while the history is
/// frozen.
/// </summary>
public partial class CircuitPathRenderer : IDisposable
{
    #region cascade&inject&params

    [CascadingParameter]
    private CascadingSchemeEditorContext Context { get; set; } = default!;

    #endregion

    /// <summary>
    /// The parts, cables, and terminals whose <c>Changed</c> event renders the paths again.
    /// </summary>
    private PartChangeObserver observer = default!;

    /// <summary>
    /// Finds the point of the scheme the terminal is attached to. A terminal can be attached to another terminal, so the
    /// attachments are followed until a point of the circuit; null when there is none.
    /// </summary>
    private ConnectionPoint? GetCircuitPoint(SourceGroundPair pair, CircuitPart terminal)
    {
        var point = pair.GetAttachment(terminal);
        while (point is not null && !Context.State.Circuit.Parts.Contains(point.Owner))
        {
            var ownerPair = Context.State.SourceGroundPairs.FirstOrDefault(candidate => ReferenceEquals(candidate.PowerSource, point.Owner) ||
                ReferenceEquals(candidate.Ground, point.Owner));
            point = ownerPair?.GetAttachment((CircuitPart)point.Owner);
        }
        return point;
    }

    /// <summary>
    /// The points the path continues to from the point: external connections and the connections inside its part. A
    /// potentiometer segment with the whole track resistance is left out, because the wiper is fully on the other side.
    /// </summary>
    private static IEnumerable<ConnectionPoint> GetNeighbors(ConnectionPoint point) => point.GetConnectedPoints(point)
        .Concat(point.Owner.GetElectricalConnections()
            .Where(connection => connection.Potentiometer is null || connection.Resistance < connection.Potentiometer.Resistance)
            .Where(connection => ReferenceEquals(connection.From, point) || ReferenceEquals(connection.To, point))
            .Select(connection => ReferenceEquals(connection.From, point) ? connection.To : connection.From))
        .Distinct();

    /// <summary>
    /// SVG path data of every connection reachable from the power source, each connection once.
    /// </summary>
    private IEnumerable<string> GetPathPoints(SourceGroundPair pair)
    {
        var source = GetCircuitPoint(pair, pair.PowerSource);
        if (source is null)
        {
            yield break;
        }

        var visited = new HashSet<ConnectionPoint> { source };
        var connections = new HashSet<(ConnectionPoint, ConnectionPoint)>();
        var pending = new Queue<ConnectionPoint>();
        pending.Enqueue(source);

        while (pending.TryDequeue(out var point))
        {
            foreach (var connected in GetNeighbors(point))
            {
                if (visited.Add(connected))
                {
                    pending.Enqueue(connected);
                }

                // Render every reachable connection, including loops, once in either direction.
                if (connections.Contains((connected, point)) || !connections.Add((point, connected)))
                {
                    continue;
                }

                yield return GetPolylinePoints([point, connected]);
            }
        }
    }

    /// <summary>
    /// SVG path data of the connections on any simple path from the power source to the ground, each connection once;
    /// empty when the ground cannot be reached.
    /// </summary>
    private IReadOnlyList<string> GetShortCircuitPathPoints(SourceGroundPair pair)
    {
        var source = GetCircuitPoint(pair, pair.PowerSource);
        var ground = GetCircuitPoint(pair, pair.Ground);
        if (source is null || ground is null)
        {
            return [];
        }
        if (ReferenceEquals(source, ground))
        {
            return [GetPolylinePoints([source])];
        }

        var discovery = new Dictionary<ConnectionPoint, int>();
        var lowest = new Dictionary<ConnectionPoint, int>();
        var reachesGround = new HashSet<ConnectionPoint>();
        var edges = new Stack<(ConnectionPoint From, ConnectionPoint To)>();
        var pending = new Stack<(ConnectionPoint Point, ConnectionPoint? Parent, ConnectionPoint[] Neighbors, int NextIndex)>();
        var paths = new List<string>();

        void AddPoint(ConnectionPoint point, ConnectionPoint? parent)
        {
            discovery[point] = discovery.Count;
            lowest[point] = discovery[point];
            if (ReferenceEquals(point, ground))
            {
                reachesGround.Add(point);
            }
            var neighbors = GetNeighbors(point).ToArray();
            pending.Push((point, parent, neighbors, 0));
        }

        // Biconnected blocks on the source-to-ground branch contain exactly the edges on simple paths.
        // Collect their edges once instead of enumerating exponentially many overlapping paths.
        AddPoint(source, null);
        while (pending.TryPop(out var frame))
        {
            var (point, parent, neighbors, nextIndex) = frame;
            if (nextIndex < neighbors.Length)
            {
                pending.Push((point, parent, neighbors, nextIndex + 1));
                var connected = neighbors[nextIndex];
                if (ReferenceEquals(connected, parent))
                {
                    continue;
                }
                if (!discovery.TryGetValue(connected, out var connectedOrder))
                {
                    edges.Push((point, connected));
                    AddPoint(connected, point);
                }
                else if (connectedOrder < discovery[point])
                {
                    edges.Push((point, connected));
                    lowest[point] = Math.Min(lowest[point], connectedOrder);
                }
                continue;
            }

            if (parent is null)
            {
                continue;
            }
            var containsGround = reachesGround.Contains(point);
            if (containsGround)
            {
                reachesGround.Add(parent);
            }
            lowest[parent] = Math.Min(lowest[parent], lowest[point]);
            if (lowest[point] < discovery[parent])
            {
                continue;
            }

            // A block attached through only one point cannot lead to ground unless ground is in its subtree.
            (ConnectionPoint From, ConnectionPoint To) edge;
            do
            {
                edge = edges.Pop();
                if (containsGround)
                {
                    paths.Add(GetPolylinePoints([edge.From, edge.To]));
                }
            }
            while (!ReferenceEquals(edge.From, parent) || !ReferenceEquals(edge.To, point));
        }

        return paths;
    }

    /// <summary>
    /// Builds SVG path data through the points; between the two ends of a cable it follows the cable's route.
    /// </summary>
    private string GetPolylinePoints(IReadOnlyList<ConnectionPoint> path)
    {
        var start = SourceGroundPair.GetPointPosition(path[0], Context.State.SourceGroundPairs);
        var data = new System.Text.StringBuilder(FormattableString.Invariant($"M {start.X},{start.Y}"));
        for (var index = 1; index < path.Count; index++)
        {
            var previous = path[index - 1];
            var current = path[index];
            if (previous.Owner is CablePart cable && ReferenceEquals(current.Owner, cable))
            {
                data.Append(' ').Append(cable.GetPathData(!ReferenceEquals(previous, cable.Points[0])));
            }
            else
            {
                var position = SourceGroundPair.GetPointPosition(current, Context.State.SourceGroundPairs);
                data.Append(FormattableString.Invariant($" L {position.X},{position.Y}"));
            }
        }

        return data.ToString();
    }

    /// <summary>
    /// Inverts a color in the #RRGGBB format.
    /// </summary>
    private static string GetInvertedColor(string color) =>
        $"#{(Convert.ToInt32(color[1..], 16) ^ 0xFFFFFF):X6}";

    protected override void OnInitialized()
    {
        observer = new PartChangeObserver(HandleChanged);
        Context.History.FrozenChanged += StateHasChanged;
    }

    /// <summary>
    /// Keeps the <c>Changed</c> subscriptions in step with the parts and terminals in the scheme.
    /// </summary>
    protected override void OnParametersSet() => observer.Observe(Context.State.Circuit.Parts.Concat(
        Context.State.SourceGroundPairs.SelectMany(pair => new[] { pair.PowerSource, pair.Ground })));

    // While the history is frozen the paths are hidden; they are drawn again when it unfreezes.
    private void HandleChanged()
    {
        if (!Context.History.IsFrozen)
        {
            StateHasChanged();
        }
    }

    public void Dispose()
    {
        Context.History.FrozenChanged -= StateHasChanged;
        observer.Dispose();
    }
}
