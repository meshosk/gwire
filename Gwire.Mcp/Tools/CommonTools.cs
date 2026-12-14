using ModelContextProtocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json;

namespace Gwire.Mcp.Tools;

/// <summary>
/// MCP tools shared by schemes and parts. Like all tools, they forward their arguments to the connected Gwire app
/// (CommonCommands in the app).
/// </summary>
[McpServerToolType]
public class CommonTools(GwireAppConnection app)
{
    public const string CatalogIndex = "Index of the part in the catalog (the parts loaded in the app), as search_parts or create_part returns it.";

    [McpServerTool(Name = "list_tags", ReadOnly = true), Description("Lists the catalog tags (loaded in the app), the only tags parts and schemes may use. Tags changed in the repo (repo_add_tags, ...) appear here only after the repo is pushed and the app reloads the catalog.")]
    public Task<string> ListTags(CancellationToken cancellationToken) =>
        app.CallAsync("list_tags", new { }, cancellationToken);

    [McpServerTool(Name = "move_file_to"),
     Description("Moves a .json file, for example an export, to another path; a different file name renames it. Relative paths are resolved against the server directory. Returns the new path.")]
    public string MoveFileTo(
        [Description("Path of the .json file to move.")] string source,
        [Description("New path of the file, including the file name ending with .json.")] string destination)
    {
        var sourcePath = Path.GetFullPath(source, AppContext.BaseDirectory);
        var destinationPath = Path.GetFullPath(destination, AppContext.BaseDirectory);
        if (!IsJsonFile(sourcePath) || !IsJsonFile(destinationPath))
        {
            throw new McpException("Only .json files can be moved, and the destination must end with .json.");
        }

        try
        {
            File.Move(sourcePath, destinationPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new McpException($"The file could not be moved: {exception.Message}");
        }
        return destinationPath;
    }

    /// <summary>
    /// Saves an export answered by the app (<c>{ fileName, content }</c>) in the export_{kind} directory next to the
    /// server and returns its path. An existing file name gets the suffix _1, _2, and so on.
    /// </summary>
    public static async Task<string> SaveExportAsync(string response, string kind, CancellationToken cancellationToken)
    {
        using var export = JsonDocument.Parse(response);
        var fileName = Path.GetFileName(export.RootElement.GetProperty("fileName").GetString()!);
        var content = export.RootElement.GetProperty("content").GetString()!;
        var directory = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"export_{kind}")).FullName;

        // "Name.scheme.json" becomes "Name_1.scheme.json"; "scheme.json" (no name) becomes "scheme_1.json".
        var ending = fileName.EndsWith($".{kind}.json", StringComparison.OrdinalIgnoreCase) ? $".{kind}.json" : ".json";
        var stem = fileName[..^ending.Length];
        for (var suffix = 0; ; suffix++)
        {
            var path = Path.Combine(directory, suffix == 0 ? fileName : $"{stem}_{suffix}{ending}");
            try
            {
                // CreateNew fails on an existing file, so a name is never overwritten.
                await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                await using var writer = new StreamWriter(stream);
                await writer.WriteAsync(content.AsMemory(), cancellationToken);
                return path;
            }
            catch (IOException) when (File.Exists(path))
            {
            }
        }
    }

    private static bool IsJsonFile(string path) => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
}
