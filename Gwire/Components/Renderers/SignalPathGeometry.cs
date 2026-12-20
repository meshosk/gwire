using Gwire.Models;
using Gwire.Models.Base;
using System.Text;

namespace Gwire.Components.Renderers;

/// <summary>
/// Places neighboring signal bands along the cable's straight and rounded segments.
/// </summary>
internal static class SignalPathGeometry
{
    /// <summary>
    /// Start and end select a part of a straight connection (0 to 1); cable routes are always whole.
    /// </summary>
    public static string GetPath(ConnectionPoint from, ConnectionPoint to, float offset, float start = 0, float end = 1)
    {
        var route = GetRoute(from, to);
        if (route.Count < 2)
        {
            return string.Empty;
        }

        var points = route.Select((vertex, index) => Offset(route, index, offset)).ToArray();
        if (points.Length == 2)
        {
            var (first, last) = (points[0], points[1]);
            points = [Interpolate(first, last, start), Interpolate(first, last, end)];
        }
        var path = new StringBuilder(FormattableString.Invariant($"M {points[0].X},{points[0].Y}"));
        for (var index = 1; index < points.Length - 1; index++)
        {
            var corner = points[index];
            if (route[index].IsRounded)
            {
                var entry = new Point((points[index - 1].X + corner.X) / 2, (points[index - 1].Y + corner.Y) / 2);
                var exit = new Point((corner.X + points[index + 1].X) / 2, (corner.Y + points[index + 1].Y) / 2);
                path.Append(FormattableString.Invariant($" L {entry.X},{entry.Y} Q {corner.X},{corner.Y} {exit.X},{exit.Y}"));
            }
            else
            {
                path.Append(FormattableString.Invariant($" L {corner.X},{corner.Y}"));
            }
        }
        path.Append(FormattableString.Invariant($" L {points[^1].X},{points[^1].Y}"));
        return path.ToString();
    }

    /// <summary>
    /// The whole band as straight pieces; rounded corners are approximated.
    /// </summary>
    public static Point[] GetPolyline(ConnectionPoint from, ConnectionPoint to, float offset)
    {
        var route = GetRoute(from, to);
        var points = route.Select((vertex, index) => Offset(route, index, offset)).ToArray();
        var polyline = new List<Point>();
        for (var index = 0; index < points.Length; index++)
        {
            if (index == 0 || index == points.Length - 1 || !route[index].IsRounded)
            {
                polyline.Add(points[index]);
                continue;
            }

            var entry = Interpolate(points[index - 1], points[index], 0.5f);
            var exit = Interpolate(points[index], points[index + 1], 0.5f);
            for (var step = 0; step <= 6; step++)
            {
                var t = step / 6f;
                polyline.Add(Interpolate(Interpolate(entry, points[index], t), Interpolate(points[index], exit, t), t));
            }
        }
        return [.. polyline];
    }

    /// <summary>
    /// Short pieces of the top band where it crosses the band under it, for its outline.
    /// Crossings near the ends of either band are left out, as bands meeting at a point do not cross.
    /// </summary>
    public static IEnumerable<string> GetCrossings(Point[] top, float topWidth, Point[] under, float underWidth, float outline)
    {
        var endDistance = (topWidth + underWidth) / 2 + outline;
        for (var topIndex = 1; topIndex < top.Length; topIndex++)
        {
            for (var underIndex = 1; underIndex < under.Length; underIndex++)
            {
                var (a, b, c, d) = (top[topIndex - 1], top[topIndex], under[underIndex - 1], under[underIndex]);
                var topDelta = new Point(b.X - a.X, b.Y - a.Y);
                var underDelta = new Point(d.X - c.X, d.Y - c.Y);
                var denominator = topDelta.X * underDelta.Y - topDelta.Y * underDelta.X;
                if (MathF.Abs(denominator) < 0.0001f)
                {
                    continue;
                }

                var topFraction = ((c.X - a.X) * underDelta.Y - (c.Y - a.Y) * underDelta.X) / denominator;
                var underFraction = ((c.X - a.X) * topDelta.Y - (c.Y - a.Y) * topDelta.X) / denominator;
                if (topFraction < 0 || topFraction > 1 || underFraction < 0 || underFraction > 1)
                {
                    continue;
                }

                var crossing = Interpolate(a, b, topFraction);
                if (new[] { top[0], top[^1], under[0], under[^1] }.Any(end => Distance(end, crossing) < endDistance))
                {
                    continue;
                }

                var topLength = Distance(a, b);
                var sine = MathF.Abs(denominator) / (topLength * Distance(c, d));
                var half = (underWidth / 2 + outline) / Math.Max(sine, 0.3f) / topLength;
                var start = Interpolate(a, b, topFraction - half);
                var end = Interpolate(a, b, topFraction + half);
                yield return FormattableString.Invariant($"M {start.X},{start.Y} L {end.X},{end.Y}");
            }
        }
    }

    /// <summary>
    /// The smallest box around the line. Callers compute it once per line and skip pairs that do not <see cref="Overlap"/>
    /// before <see cref="GetCrossings"/>, which tests every pair of segments.
    /// </summary>
    public static (Point Min, Point Max) GetBounds(Point[] line)
    {
        var (minX, minY, maxX, maxY) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        foreach (var point in line)
        {
            minX = MathF.Min(minX, point.X);
            minY = MathF.Min(minY, point.Y);
            maxX = MathF.Max(maxX, point.X);
            maxY = MathF.Max(maxY, point.Y);
        }
        return (new Point(minX, minY), new Point(maxX, maxY));
    }

    /// <summary>
    /// Lines whose bounding boxes do not overlap cannot cross.
    /// </summary>
    public static bool Overlap((Point Min, Point Max) first, (Point Min, Point Max) second) =>
        first.Min.X <= second.Max.X && second.Min.X <= first.Max.X && first.Min.Y <= second.Max.Y && second.Min.Y <= first.Max.Y;

    private static List<(Point Position, bool IsRounded)> GetRoute(ConnectionPoint from, ConnectionPoint to)
    {
        List<(Point Position, bool IsRounded)> route;
        if (from.Owner is CablePart cable && ReferenceEquals(to.Owner, cable))
        {
            route = [(cable.Points[0].LocalPosition, false)];
            route.AddRange(cable.BendPoints.Select(bend => (bend.Position, bend.IsRounded)));
            route.Add((cable.Points[1].LocalPosition, false));
            if (!ReferenceEquals(from, cable.Points[0]))
            {
                route.Reverse();
            }
        }
        else
        {
            route = [(GetPosition(from), false), (GetPosition(to), false)];
        }

        // Coincident attachment points need no SVG segment or lane offset.
        for (var index = route.Count - 1; index > 0; index--)
        {
            if (route[index].Position.Equals(route[index - 1].Position))
            {
                route.RemoveAt(index);
            }
        }
        return route;
    }

    public static Point GetPosition(ConnectionPoint point) => point.Owner is CircuitPart part
        ? new Point(part.SchemePosition.X + point.LocalPosition.X, part.SchemePosition.Y + point.LocalPosition.Y)
        : point.LocalPosition;

    private static Point Offset(IReadOnlyList<(Point Position, bool IsRounded)> route, int index, float offset)
    {
        var position = route[index].Position;
        var previous = GetNormal(route[Math.Max(0, index - 1)].Position, position);
        var next = GetNormal(position, route[Math.Min(route.Count - 1, index + 1)].Position);
        if (index == 0)
        {
            previous = next;
        }
        if (index == route.Count - 1)
        {
            next = previous;
        }

        // Limit the miter at sharp turns so neighboring bands do not spike away from the cable.
        var divisor = Math.Max(0.5f, 1 + previous.X * next.X + previous.Y * next.Y);
        return new Point(position.X + (previous.X + next.X) * offset / divisor,
            position.Y + (previous.Y + next.Y) * offset / divisor);
    }

    private static float Distance(Point from, Point to) => MathF.Sqrt(MathF.Pow(to.X - from.X, 2) + MathF.Pow(to.Y - from.Y, 2));

    private static Point Interpolate(Point from, Point to, float position) =>
        new(from.X + (to.X - from.X) * position, from.Y + (to.Y - from.Y) * position);

    private static Point GetNormal(Point from, Point to)
    {
        var x = to.X - from.X;
        var y = to.Y - from.Y;
        var length = MathF.Sqrt(x * x + y * y);
        return length == 0 ? new Point() : new Point(-y / length, x / length);
    }
}
