using Gwire.Services.AiBridge.Models;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace Gwire.Mcp.Tools;

/// <summary>
/// MCP tools for catalog parts. Each one forwards its arguments to the connected Gwire app, which executes it on its
/// own state (PartCommands in the app). SVG files (svgFile) are read here, so their content does not pass through the
/// AI.
/// </summary>
[McpServerToolType]
public class PartTools(GwireAppConnection app, IConfiguration configuration)
{
    private const string SvgFile = "Path of an .svg file: absolute, or relative to <repo>/source (as repo_list_files returns svgs; needs the repo, the local clone of the parts repository).";

    [McpServerTool(Name = "search_parts", ReadOnly = true),
     Description("Searches the catalog: the parts loaded in the app (from the parts repository on GitHub, plus parts created or saved in this session). Returns catalogIndex, name, description, tags, and pins of each match.")]
    public Task<string> SearchParts(
        [Description("Words that must all appear in the name or description. Empty lists all parts.")] string? text,
        [Description("Tags the part must all have.")] string[]? tags,
        CancellationToken cancellationToken) =>
        app.CallAsync("search_parts", new { text, tags }, cancellationToken);

    [McpServerTool(Name = "get_part", ReadOnly = true),
     Description("Returns the full definition of a catalog part: pins, elements (coils, resistors, capacitors, outputs, potentiometers), and state groups with the pins each state connects.")]
    public Task<string> GetPart([Description(CommonTools.CatalogIndex)] int catalogIndex, CancellationToken cancellationToken) =>
        app.CallAsync("get_part", new { catalogIndex }, cancellationToken);

    [McpServerTool(Name = "create_part"),
     Description("Creates a new part from a definition and saves it in the app's catalog for this session, so add_part can use it at once. Use it when a needed part does not exist. Returns the new catalogIndex. The part is lost when the app is reloaded unless it is exported (export_part).")]
    public async Task<string> CreatePart(
        AiPartDefinition definition,
        [Description(SvgFile + " Used as svgMarkup, which must then be empty.")] string? svgFile,
        CancellationToken cancellationToken)
    {
        if (svgFile is not null)
        {
            if (!string.IsNullOrEmpty(definition.SvgMarkup))
            {
                throw new McpException("Give either svgMarkup or svgFile, not both.");
            }
            definition.SvgMarkup = await ReadSvgAsync(svgFile, cancellationToken);
        }
        return await app.CallAsync("create_part", new { definition }, cancellationToken);
    }

    [McpServerTool(Name = "update_part"),
     Description("Replaces a catalog part with a part built from the definition, like editing it in the part editor and saving locally. The part keeps its Id (schemes refer to it), so repo_save_part with overwrite then updates its repo file. Without svgMarkup or svgFile the part keeps its artwork with its position and rotation (svgX, svgY, svgRotation are then ignored). Give the whole definition: pins, elements, and states that are left out are removed. Returns the catalogIndex.")]
    public async Task<string> UpdatePart(
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        AiPartDefinition definition,
        [Description(SvgFile + " Used as svgMarkup, which must then be empty.")] string? svgFile,
        CancellationToken cancellationToken)
    {
        if (svgFile is not null)
        {
            if (!string.IsNullOrEmpty(definition.SvgMarkup))
            {
                throw new McpException("Give either svgMarkup or svgFile, not both.");
            }
            definition.SvgMarkup = await ReadSvgAsync(svgFile, cancellationToken);
        }
        return await app.CallAsync("update_part", new { catalogIndex, definition }, cancellationToken);
    }

    [McpServerTool(Name = "set_part_svg"),
     Description("Replaces only the artwork (SVG) of a catalog part, like changing it in the part editor and saving locally; pins, elements, and states stay. Give either svgMarkup or svgFile.")]
    public async Task<string> SetPartSvg(
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        [Description("A complete <svg> element with a viewBox.")] string? svgMarkup,
        [Description(SvgFile)] string? svgFile,
        CancellationToken cancellationToken)
    {
        if ((svgMarkup is null) == (svgFile is null))
        {
            throw new McpException("Give either svgMarkup or svgFile.");
        }
        svgMarkup ??= await ReadSvgAsync(svgFile!, cancellationToken);
        return await app.CallAsync("set_part_svg", new { catalogIndex, svgMarkup }, cancellationToken);
    }

    [McpServerTool(Name = "get_svg_info", ReadOnly = true),
     Description("Reads an .svg file without returning its content: viewBox, title, and pins (label, x, y) from its pin marks: a circle, ellipse, or rect with id \"pin-<label>\", or a group with that id containing one such shape; positions include all transforms, and hidden marks count. Set the part's width and height to the viewBox size so pin positions can be used as they are. Without marks it returns a message and candidate points (small circles and rects), which are only guesses. warnings list broken marks.")]
    public async Task<object> GetSvgInfo([Description(SvgFile)] string svgFile, CancellationToken cancellationToken)
    {
        var svgMarkup = await ReadSvgAsync(svgFile, cancellationToken);
        try
        {
            return SvgInfo.Read(svgMarkup);
        }
        catch (System.Xml.XmlException exception)
        {
            throw new McpException($"'{svgFile}' is not valid SVG: {exception.Message}");
        }
    }

    [McpServerTool(Name = "export_part"),
     Description("Saves a catalog part as Gwire part JSON (the *.part.json file format) in the export_part directory next to the server and returns the file path. Use move_file_to to move or rename it. To save into the repo, use repo_save_part instead (available only when a repo is set).")]
    public async Task<string> ExportPart([Description(CommonTools.CatalogIndex)] int catalogIndex, CancellationToken cancellationToken) =>
        await CommonTools.SaveExportAsync(await app.CallAsync("export_part", new { catalogIndex }, cancellationToken), "part", cancellationToken);

    /// <summary>
    /// Reads an .svg file: an absolute path, or a path relative to the source directory of the local catalog
    /// repository.
    /// </summary>
    /// <exception cref="McpException">The path is relative without a repo, or the file is not an
    /// existing .svg file.</exception>
    private async Task<string> ReadSvgAsync(string svgFile, CancellationToken cancellationToken)
    {
        var path = svgFile;
        if (!Path.IsPathRooted(path))
        {
            var repo = RepoTools.FindRepo(configuration)
                ?? throw new McpException($"'{svgFile}' is relative, but no repo is set (RepoPath). Use an absolute path.");
            path = Path.GetFullPath(path, Path.Combine(repo, "source"));
        }
        if (!path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
        {
            throw new McpException($"'{path}' is not an existing .svg file.");
        }
        return await File.ReadAllTextAsync(path, cancellationToken);
    }
}
