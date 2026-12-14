using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Gwire.Mcp;

/// <summary>
/// Reads what get_svg_info returns from an SVG without drawing it: its viewBox, title, and pin marks. A pin mark is a
/// circle, ellipse, or rect whose id is "pin-&lt;label&gt;", or a group with that id that contains exactly one such
/// shape (the layer structure of Affinity exports). Its position is the center of the shape after the transforms of the
/// shape and all its ancestors. Hidden or transparent marks are found too.
/// </summary>
public static partial class SvgInfo
{
    /// <summary>The id prefix of a pin mark.</summary>
    public const string PinPrefix = "pin-";

    /// <summary>At most this many candidates are returned for an SVG without pin marks.</summary>
    private const int MaxCandidates = 50;

    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    private static readonly string[] MarkShapes = ["circle", "ellipse", "rect"];

    /// <summary>
    /// Reads viewBox, title, pins (label, x, y), and warnings about broken marks. Without pin marks it adds a message
    /// and candidates: centers of small circles, ellipses, and rects with the id of the shape or its nearest named
    /// ancestor.
    /// </summary>
    /// <exception cref="System.Xml.XmlException">The text is not XML.</exception>
    public static object Read(string svgMarkup)
    {
        var root = XDocument.Parse(svgMarkup).Root ?? throw new System.Xml.XmlException("The SVG is empty.");
        var viewBox = ReadViewBox(root);
        var warnings = new List<string>();
        var pins = new List<object>();
        var labels = new HashSet<string>();

        foreach (var element in Elements(root).Where(element => Id(element)?.StartsWith(PinPrefix, StringComparison.Ordinal) == true))
        {
            var id = Id(element)!;
            var label = id[PinPrefix.Length..];
            if (label.Length == 0)
            {
                warnings.Add($"'{id}' has no label after '{PinPrefix}'.");
                continue;
            }

            var shape = MarkShapes.Contains(element.Name.LocalName)
                ? element
                : element.Name.LocalName == "g" && Elements(element).Where(IsMarkShape).ToList() is [var single]
                    ? single
                    : null;
            if (shape is null)
            {
                warnings.Add(element.Name.LocalName == "g"
                    ? $"Group '{id}' must contain exactly one circle, ellipse, or rect."
                    : $"'{id}' is a {element.Name.LocalName}; a pin mark must be a circle, ellipse, or rect.");
                continue;
            }
            if (!labels.Add(label))
            {
                warnings.Add($"The pin label '{label}' is marked more than once.");
                continue;
            }
            var center = Center(shape);
            pins.Add(new { label, x = Round(center.X), y = Round(center.Y) });
        }

        if (pins.Count > 0)
        {
            return new { viewBox, title = Title(root), pins, warnings };
        }

        var smallSize = Math.Max(viewBox[2], viewBox[3]) * 0.05f;
        var candidates = Elements(root).Where(IsMarkShape).Where(shape => Size(shape) <= smallSize * 2)
            .Take(MaxCandidates)
            .Select(shape => (shape, center: Center(shape)))
            .Select(entry => new
            {
                id = entry.shape.AncestorsAndSelf().Select(Id).FirstOrDefault(id => id is not null),
                x = Round(entry.center.X),
                y = Round(entry.center.Y)
            });
        return new
        {
            viewBox,
            title = Title(root),
            pins,
            warnings,
            message = $"No {PinPrefix}* marks found. The candidates are small circles, ellipses, and rects; pin positions taken from them are guesses.",
            candidates
        };
    }

    /// <summary>The drawn elements below an element, without the definitions (defs, gradients, patterns).</summary>
    private static IEnumerable<XElement> Elements(XElement parent) =>
        parent.Elements().Where(element => element.Name.LocalName != "defs")
            .SelectMany(element => Elements(element).Prepend(element));

    private static bool IsMarkShape(XElement element) => MarkShapes.Contains(element.Name.LocalName);

    private static string? Id(XElement element) => (string?)element.Attribute("id");

    private static string? Title(XElement root) => root.Element(Svg + "title")?.Value.Trim() ?? root.Element("title")?.Value.Trim();

    /// <summary>The viewBox as [x, y, width, height]; without one, the width and height attributes.</summary>
    private static float[] ReadViewBox(XElement root) =>
        Numbers((string?)root.Attribute("viewBox")) is [var x, var y, var width, var height]
            ? [x, y, width, height]
            : [0, 0, Number(root, "width"), Number(root, "height")];

    /// <summary>The center of a mark shape in SVG coordinates, after all transforms.</summary>
    private static Vector2 Center(XElement shape)
    {
        var local = shape.Name.LocalName == "rect"
            ? new Vector2(Number(shape, "x") + Number(shape, "width") / 2, Number(shape, "y") + Number(shape, "height") / 2)
            : new Vector2(Number(shape, "cx"), Number(shape, "cy"));
        return shape.AncestorsAndSelf()
            .Select(element => Transform((string?)element.Attribute("transform")))
            .Aggregate(local, Vector2.Transform);
    }

    /// <summary>The size of a mark shape: the diameter or the larger side.</summary>
    private static float Size(XElement shape) => shape.Name.LocalName switch
    {
        "circle" => Number(shape, "r") * 2,
        "ellipse" => Math.Max(Number(shape, "rx"), Number(shape, "ry")) * 2,
        _ => Math.Max(Number(shape, "width"), Number(shape, "height"))
    };

    /// <summary>Parses a transform list (matrix, translate, scale, rotate, skewX, skewY) into one matrix.</summary>
    private static Matrix3x2 Transform(string? transform)
    {
        var result = Matrix3x2.Identity;
        if (transform is null)
        {
            return result;
        }
        foreach (Match match in TransformFunctions().Matches(transform))
        {
            var values = Numbers(match.Groups["values"].Value);
            float At(int index, float fallback = 0) => index < values.Length ? values[index] : fallback;
            var step = match.Groups["name"].Value switch
            {
                "matrix" when values.Length == 6 => new Matrix3x2(values[0], values[1], values[2], values[3], values[4], values[5]),
                "translate" => Matrix3x2.CreateTranslation(At(0), At(1)),
                "scale" => Matrix3x2.CreateScale(At(0, 1), At(1, At(0, 1))),
                "rotate" => Matrix3x2.CreateRotation(At(0) * MathF.PI / 180, new Vector2(At(1), At(2))),
                "skewX" => Matrix3x2.CreateSkew(At(0) * MathF.PI / 180, 0),
                "skewY" => Matrix3x2.CreateSkew(0, At(0) * MathF.PI / 180),
                _ => Matrix3x2.Identity
            };
            // The functions of a list apply from right to left, so the leftmost one applies last.
            result = step * result;
        }
        return result;
    }

    private static float Number(XElement element, string attribute) =>
        Numbers((string?)element.Attribute(attribute)) is [var value, ..] ? value : 0;

    private static float[] Numbers(string? text) => text is null
        ? []
        : [.. NumberPattern().Matches(text).Select(match => float.Parse(match.Value, CultureInfo.InvariantCulture))];

    private static float Round(float value) => MathF.Round(value, 1);

    [GeneratedRegex(@"(?<name>[a-zA-Z]+)\s*\((?<values>[^)]*)\)")]
    private static partial Regex TransformFunctions();

    [GeneratedRegex(@"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")]
    private static partial Regex NumberPattern();
}
