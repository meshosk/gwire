using System.ComponentModel;

namespace Gwire.Services.AiBridge.Models;

/// <summary>A bend point of a cable route, in scheme coordinates (get_cable_route, set_cable_route).</summary>
public class AiBendPoint
{
    [Description("X in scheme coordinates.")]
    public float X { get; set; }

    [Description("Y in scheme coordinates.")]
    public float Y { get; set; }

    [Description("Rounded corner instead of a sharp one.")]
    public bool Rounded { get; set; }
}
