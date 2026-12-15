using Microsoft.AspNetCore.Components;

namespace Gwire.Models.Base;

/// <summary>
/// Represents a group of some or all interconnected points within a circuit part.
/// </summary>
public class ConnectionGroup
{
    private static readonly string[] LineColors =
    [
        "#e63946",
        "#f4a261",
        "#e9c46a",
        "#2a9d8f",
        "#277da1",
        "#5e60ce",
        "#9d4edd",
        "#d65db1",
        "#43aa8b",
        "#6c757d"
    ];

    /// <summary>
    /// Interconnected points. Not all points of a part can be in the point group.
    /// </summary>
    public List<ConnectionPoint> ConnectedPints { get; set; } = [];

    public static string GetLineColor(int groupIndex)
    {
        var colorIndex = groupIndex % LineColors.Length;
        return LineColors[colorIndex < 0 ? colorIndex + LineColors.Length : colorIndex];
    }

    /// <summary>
    /// Returns the line color of the group, lightened for every next shade (0 = the line color itself).
    /// </summary>
    public static string GetLineShade(int groupIndex, int shadeIndex)
    {
        var color = GetLineColor(groupIndex);
        var white = Math.Min(shadeIndex * 0.35, 0.9);
        var channels = Enumerable.Range(0, 3)
            .Select(channel => Convert.ToInt32(color.Substring(1 + channel * 2, 2), 16))
            .Select(value => (int)Math.Round(value + (255 - value) * white));
        return "#" + string.Concat(channels.Select(value => value.ToString("x2")));
    }
}
