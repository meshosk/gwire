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
    private const string SvgFile = "Path of an .svg file, absolute or as repo_list_files returns it (needs the repo).";

    [McpServerTool(Name = "search_parts", ReadOnly = true),
     Description("Searches the catalog: the parts loaded in the app from GitHub and the locally saved ones (fromRepository false). Returns catalogIndex, name, description, tags, and pins of each match.")]
    public Task<string> SearchParts(
        [Description("Words that must all be in the name or description. Empty lists all.")] string? text,
        [Description("Tags the part must all have.")] string[]? tags,
        CancellationToken cancellationToken) =>
        app.CallAsync("search_parts", new { text, tags }, cancellationToken);

    [McpServerTool(Name = "get_part", ReadOnly = true),
     Description("Returns the full definition of a catalog part: pins, elements (coils, resistors, ...), and state groups with the pins each state connects.")]
    public Task<string> GetPart([Description(CommonTools.CatalogIndex)] int catalogIndex, CancellationToken cancellationToken) =>
        app.CallAsync("get_part", new { catalogIndex }, cancellationToken);

    [McpServerTool(Name = "create_part"),
     Description("Creates a part and saves it locally in the app, so add_part can use it at once. Use it when the catalog has no such part. Returns its catalogIndex, and a warning when the browser may delete the data.")]
    public async Task<string> CreatePart(
        AiPartDefinition definition,
        [Description(SvgFile + " Instead of svgMarkup.")] string? svgFile,
        [Description("Replace another local part with this name.")] bool overwrite,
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
        return await app.CallAsync("create_part", new { definition, overwrite }, cancellationToken);
    }

    [McpServerTool(Name = "update_part"),
     Description("Replaces a catalog part with the definition, saved locally; a repository part stays and the result is a new local part. Give the whole definition, anything left out is removed. Only the artwork stays when svgMarkup and svgFile are omitted; svgX, svgY, and svgRotation are then ignored. A new name keeps the old part too. With the same name, repo_save_part with overwrite then updates the repo file. Returns the catalogIndex.")]
    public async Task<string> UpdatePart(
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        AiPartDefinition definition,
        [Description(SvgFile + " Instead of svgMarkup.")] string? svgFile,
        [Description("Replace another local part with this name.")] bool overwrite,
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
        return await app.CallAsync("update_part", new { catalogIndex, definition, overwrite }, cancellationToken);
    }

    [McpServerTool(Name = "set_part_svg"),
     Description("Replaces only the artwork of a catalog part, saved locally; a repository part stays and the result is a new local part. Give svgMarkup or svgFile. Returns the catalogIndex.")]
    public async Task<string> SetPartSvg(
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        [Description("The artwork: a complete <svg> with a viewBox.")] string? svgMarkup,
        [Description(SvgFile)] string? svgFile,
        [Description("Replace another local part with this name.")] bool overwrite,
        CancellationToken cancellationToken)
    {
        if ((svgMarkup is null) == (svgFile is null))
        {
            throw new McpException("Give either svgMarkup or svgFile.");
        }
        svgMarkup ??= await ReadSvgAsync(svgFile!, cancellationToken);
        return await app.CallAsync("set_part_svg", new { catalogIndex, svgMarkup, overwrite }, cancellationToken);
    }

    [McpServerTool(Name = "delete_local_part", Destructive = true),
     Description("Deletes a locally saved part (fromRepository false) for good; schemes keep their copies. Ask the user first, unless you are sure you made it. Other catalogIndex values shift.")]
    public Task<string> DeleteLocalPart([Description(CommonTools.CatalogIndex)] int catalogIndex, CancellationToken cancellationToken) =>
        app.CallAsync("delete_local_part", new { catalogIndex }, cancellationToken);

    [McpServerTool(Name = "get_svg_info", ReadOnly = true),
     Description("Returns the viewBox, title, and pins (label, x, y) of an .svg file. Pins are circles, ellipses, or rects with id \"pin-<label>\", or groups with that id around one; transforms are included and hidden marks count. Use the viewBox size as the part's width and height, so the positions fit. Without marks returns candidates (small circles and rects), which are only guesses. warnings list broken marks.")]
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
     Description("Saves a catalog part as a .part.json file in export_part next to the server and returns the path. To save into the repo use repo_save_part, available when a repo is set.")]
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
