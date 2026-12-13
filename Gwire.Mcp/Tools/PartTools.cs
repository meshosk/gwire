using Gwire.Services.AiBridge.Models;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace Gwire.Mcp.Tools;

/// <summary>
/// MCP tools for catalog parts. Each one forwards its arguments to the connected Gwire app, which executes it on its
/// own state (PartCommands in the app).
/// </summary>
[McpServerToolType]
public class PartTools(GwireAppConnection app)
{
    [McpServerTool(Name = "search_parts", ReadOnly = true),
     Description("Searches the parts catalog (repository parts and parts created in this session). Returns catalogIndex, name, description, tags, and pins of each match.")]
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
    public Task<string> CreatePart(AiPartDefinition definition, CancellationToken cancellationToken) =>
        app.CallAsync("create_part", new { definition }, cancellationToken);

    [McpServerTool(Name = "export_part"),
     Description("Saves a catalog part as Gwire part JSON (the *.part.json file format) in the export_part directory next to the server and returns the file path. Use move_file_to to move or rename it.")]
    public async Task<string> ExportPart([Description(CommonTools.CatalogIndex)] int catalogIndex, CancellationToken cancellationToken) =>
        await CommonTools.SaveExportAsync(await app.CallAsync("export_part", new { catalogIndex }, cancellationToken), "part", cancellationToken);
}
