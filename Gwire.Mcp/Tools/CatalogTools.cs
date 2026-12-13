using ModelContextProtocol;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Gwire.Mcp.Tools;

/// <summary>
/// MCP tools that list, load, and save parts and schemes in a local clone of the gwire-parts-catalog repository. Registered only when
/// CatalogPath in appsettings.json points to a directory with index.json (see <see cref="FindCatalog"/>).
/// </summary>
[McpServerToolType]
public partial class CatalogTools(GwireAppConnection app, IConfiguration configuration)
{
    /// <summary>
    /// The Docker image of the repository's docker-manager, built (from the cache after the first time) for every
    /// rebuild_catalog_indexes.
    /// </summary>
    private const string ManagerImage = "gwire-catalog-manager";

    /// <summary>
    /// JSON written into the repository like its files: two-space indentation, \n line ends, no escaping of non-ASCII
    /// characters.
    /// </summary>
    private static readonly JsonSerializerOptions RepositoryJson = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [McpServerTool(Name = "save_part_to_catalog"),
     Description("Saves a catalog part into the parts directory of the local catalog repository, named like build_indexes.py names the files (lowercase, spaces and commas become dashes). Returns the file path. An existing file is replaced only with overwrite.")]
    public async Task<string> SavePartToCatalog(
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        [Description("Replace the file when it already exists.")] bool overwrite,
        CancellationToken cancellationToken) =>
        await SaveAsync(await app.CallAsync("export_part", new { catalogIndex }, cancellationToken), "parts", "part", overwrite, cancellationToken);

    [McpServerTool(Name = "save_scheme_to_catalog"),
     Description("Saves the open scheme into the schemes directory of the local catalog repository, named like build_indexes.py names the files (lowercase, spaces and commas become dashes). Returns the file path. An existing file is replaced only with overwrite.")]
    public async Task<string> SaveSchemeToCatalog(
        [Description("Replace the file when it already exists.")] bool overwrite,
        CancellationToken cancellationToken) =>
        await SaveAsync(await app.CallAsync("export_scheme", new { }, cancellationToken), "schemes", "scheme", overwrite, cancellationToken);

    [McpServerTool(Name = "list_catalog_files", ReadOnly = true),
     Description("Lists the part files (parts/*.part.json) and scheme files (schemes/*.scheme.json) in the local catalog repository.")]
    public object ListCatalogFiles() => new
    {
        parts = ListFiles("parts", "*.part.json"),
        schemes = ListFiles("schemes", "*.scheme.json")
    };

    [McpServerTool(Name = "list_catalog_svgs", ReadOnly = true),
     Description("Lists the .svg files in the source directory of the local catalog repository and its subdirectories, as paths relative to it (usable as svgFile). The files are named by category directory and description, for example svg/capacitors/brown-disc-capacitor.svg.")]
    public string[] ListCatalogSvgs(
        [Description("Optional text the path must contain (lowercase comparison).")] string? filter)
    {
        var source = Path.Combine(FindCatalog(configuration)!, "source");
        return Directory.Exists(source)
            ? [.. Directory.EnumerateFiles(source, "*.svg", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(source, path).Replace('\\', '/'))
                .Where(path => filter is null || path.ToLowerInvariant().Contains(filter.ToLowerInvariant(), StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)]
            : [];
    }

    [McpServerTool(Name = "load_part_from_catalog"),
     Description("Loads a part file from the parts directory of the local catalog repository into the app's catalog, like importing its JSON in the part editor and saving it locally; it replaces a part with the same Id. Returns the catalogIndex.")]
    public async Task<string> LoadPartFromCatalog(
        [Description("File name in the parts directory, as list_catalog_files returns it.")] string file,
        CancellationToken cancellationToken) =>
        await app.CallAsync("import_part", new { content = await ReadAsync("parts", file, cancellationToken) }, cancellationToken);

    [McpServerTool(Name = "load_scheme_from_catalog", Destructive = true),
     Description("Opens a scheme file from the schemes directory of the local catalog repository in the scheme editor, like importing its JSON. If the open scheme has unsaved changes, the user is asked to confirm in the app.")]
    public async Task<string> LoadSchemeFromCatalog(
        [Description("File name in the schemes directory, as list_catalog_files returns it.")] string file,
        CancellationToken cancellationToken) =>
        await app.CallAsync("import_scheme", new { content = await ReadAsync("schemes", file, cancellationToken) }, cancellationToken);

    [McpServerTool(Name = "if_tag_exists", ReadOnly = true),
     Description("Tells whether a tag exists in tags.json of the local catalog repository; the comparison is lowercase.")]
    public async Task<bool> IfTagExists(
        [Description("The tag.")] string tag,
        CancellationToken cancellationToken) =>
        (await ReadTagsAsync(cancellationToken)).Contains(tag.ToLowerInvariant());

    [McpServerTool(Name = "find_in_tags", ReadOnly = true),
     Description("Returns the tags in tags.json of the local catalog repository that contain the text; the search and the tags are lowercase.")]
    public async Task<string[]> FindInTags(
        [Description("The text to find in the tags.")] string text,
        CancellationToken cancellationToken) =>
        [.. (await ReadTagsAsync(cancellationToken)).Where(tag => tag.Contains(text.ToLowerInvariant(), StringComparison.Ordinal))];

    [McpServerTool(Name = "list_catalog_tags", ReadOnly = true),
     Description("Lists the tags in tags.json of the local catalog repository, lowercase, in the file's order.")]
    public async Task<string[]> ListCatalogTags(CancellationToken cancellationToken) =>
        await ReadTagsAsync(cancellationToken);

    [McpServerTool(Name = "add_catalog_tags"),
     Description("Adds tags (lowercase) to tags.json of the local catalog repository; existing tags are skipped. Returns the added tags. The app gets them after the repository is pushed and reloaded.")]
    public async Task<string[]> AddCatalogTags(
        [Description("The tags to add.")] string[] tags,
        CancellationToken cancellationToken)
    {
        var fileTags = await ReadTagFileAsync(cancellationToken);
        string[] added = [.. tags.Select(tag => tag.Trim().ToLowerInvariant()).Where(tag => tag.Length > 0).Distinct()
            .Where(tag => !fileTags.Contains(tag, StringComparer.OrdinalIgnoreCase))];
        if (added.Length > 0)
        {
            await WriteTagFileAsync([.. fileTags, .. added], cancellationToken);
        }
        return added;
    }

    [McpServerTool(Name = "remove_catalog_tags", Destructive = true),
     Description("Removes tags from tags.json of the local catalog repository. Fails, listing the files, when a part or scheme in the repository still uses one of them. Returns the removed tags.")]
    public async Task<string[]> RemoveCatalogTags(
        [Description("The tags to remove.")] string[] tags,
        CancellationToken cancellationToken)
    {
        var removedTags = tags.Select(tag => tag.Trim().ToLowerInvariant()).ToHashSet();
        var usages = new List<string>();
        foreach (var path in TaggedFiles())
        {
            var used = TagArrays().Matches(await File.ReadAllTextAsync(path, cancellationToken))
                .SelectMany(array => ParseTagArray(array.Groups["array"].Value))
                .Where(tag => removedTags.Contains(tag.ToLowerInvariant()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (used.Count > 0)
            {
                usages.Add($"{Path.GetRelativePath(FindCatalog(configuration)!, path)} ({string.Join(", ", used)})");
            }
        }
        if (usages.Count > 0)
        {
            throw new McpException($"The tags are still used in: {string.Join("; ", usages)}.");
        }

        var fileTags = await ReadTagFileAsync(cancellationToken);
        string[] removed = [.. fileTags.Where(tag => removedTags.Contains(tag.ToLowerInvariant()))];
        if (removed.Length > 0)
        {
            await WriteTagFileAsync([.. fileTags.Except(removed)], cancellationToken);
        }
        return removed;
    }

    [McpServerTool(Name = "rename_catalog_tag", Destructive = true),
     Description("Renames a tag (the new name lowercase) in tags.json and in every part, scheme, and schemes-index.json of the local catalog repository; when the new tag exists already, the two merge. Returns the changed files.")]
    public async Task<string[]> RenameCatalogTag(
        [Description("The current tag.")] string from,
        [Description("The new tag.")] string to,
        CancellationToken cancellationToken)
    {
        to = to.Trim().ToLowerInvariant();
        if (to.Length == 0)
        {
            throw new McpException("The new tag is empty.");
        }

        var fileTags = await ReadTagFileAsync(cancellationToken);
        if (!fileTags.Contains(from, StringComparer.OrdinalIgnoreCase))
        {
            throw new McpException($"'{from}' is not in tags.json. Use find_in_tags.");
        }
        var catalog = FindCatalog(configuration)!;
        var changed = new List<string> { "tags.json" };
        await WriteTagFileAsync(RenameTag(fileTags, from, to), cancellationToken);

        foreach (var path in TaggedFiles())
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken);
            var renamed = TagArrays().Replace(text, array =>
            {
                var arrayText = array.Groups["array"].Value;
                var tags = ParseTagArray(arrayText);
                return tags.Contains(from, StringComparer.OrdinalIgnoreCase)
                    ? array.Value[..^arrayText.Length] + FormatTagArray(arrayText, RenameTag(tags, from, to))
                    : array.Value;
            });
            if (renamed != text)
            {
                await File.WriteAllTextAsync(path, renamed, cancellationToken);
                changed.Add(Path.GetRelativePath(catalog, path));
            }
        }
        return [.. changed];
    }

    [McpServerTool(Name = "rebuild_catalog_indexes", Destructive = true),
     Description("Runs docker-manager/build_indexes.py of the local catalog repository once in Docker: renames the part and scheme files to lowercase (spaces and commas become dashes) and rewrites parts-index.json and schemes-index.json. Returns the script's output. Needs Docker.")]
    public async Task<string> RebuildCatalogIndexes(CancellationToken cancellationToken)
    {
        var catalog = FindCatalog(configuration)!;
        await RunAsync("docker", ["build", "--quiet", "--tag", ManagerImage, Path.Combine(catalog, "docker-manager")],
            cancellationToken);
        List<string> run = ["run", "--rm", "--volume", $"{catalog}:/catalog"];
        if (!OperatingSystem.IsWindows())
        {
            // The renamed and written files belong to the user, not to root.
            run.AddRange(["--user", $"{getuid()}:{getgid()}"]);
        }
        return await RunAsync("docker", [.. run, ManagerImage, "python", "/app/build_indexes.py", "--root", "/catalog"],
            cancellationToken);
    }

    /// <summary>
    /// Returns the full path of the catalog repository from CatalogPath (relative to the working directory), or null
    /// when it is not set or the directory has no index.json.
    /// </summary>
    public static string? FindCatalog(IConfiguration configuration) =>
        configuration["CatalogPath"] is { Length: > 0 } path && File.Exists(Path.Combine(Path.GetFullPath(path), "index.json"))
            ? Path.GetFullPath(path)
            : null;

    /// <summary>
    /// Returns the names of the files in a directory of the catalog repository, sorted.
    /// </summary>
    private string[] ListFiles(string directory, string pattern)
    {
        var path = Path.Combine(FindCatalog(configuration)!, directory);
        return Directory.Exists(path)
            ? [.. Directory.EnumerateFiles(path, pattern).Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase)!]
            : [];
    }

    /// <summary>
    /// Reads the tags from tags.json in the catalog repository, lowercase.
    /// </summary>
    /// <exception cref="McpException">tags.json does not exist.</exception>
    private async Task<string[]> ReadTagsAsync(CancellationToken cancellationToken) =>
        [.. (await ReadTagFileAsync(cancellationToken)).Select(tag => tag.ToLowerInvariant())];

    /// <summary>
    /// Reads the tags from tags.json in the catalog repository as they are written there.
    /// </summary>
    /// <exception cref="McpException">tags.json does not exist.</exception>
    private async Task<List<string>> ReadTagFileAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(FindCatalog(configuration)!, "tags.json");
        if (!File.Exists(path))
        {
            throw new McpException($"'{path}' does not exist.");
        }
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<List<string>>(stream, cancellationToken: cancellationToken) ?? [];
    }

    /// <summary>
    /// Writes tags.json in the catalog repository like the catalog manager saves it: sorted (ordinal, as Python's
    /// sort), in the repository's JSON style, ending with a line break.
    /// </summary>
    private async Task WriteTagFileAsync(List<string> tags, CancellationToken cancellationToken) =>
        await File.WriteAllTextAsync(Path.Combine(FindCatalog(configuration)!, "tags.json"),
            JsonSerializer.Serialize(tags.Order(StringComparer.Ordinal), RepositoryJson) + "\n", cancellationToken);

    /// <summary>
    /// The files whose tags rename_catalog_tag and remove_catalog_tags look at: parts/*.part.json,
    /// schemes/*.scheme.json, and schemes-index.json.
    /// </summary>
    private IEnumerable<string> TaggedFiles()
    {
        var catalog = FindCatalog(configuration)!;
        return ListFiles("parts", "*.part.json").Select(file => Path.Combine(catalog, "parts", file))
            .Concat(ListFiles("schemes", "*.scheme.json").Select(file => Path.Combine(catalog, "schemes", file)))
            .Append(Path.Combine(catalog, "schemes-index.json"))
            .Where(File.Exists);
    }

    /// <summary>
    /// Replaces <paramref name="from"/> (any case) with <paramref name="to"/> in a tag list; when the list already has
    /// <paramref name="to"/>, the old tag is only removed.
    /// </summary>
    private static List<string> RenameTag(List<string> tags, string from, string to) =>
        [.. tags.Select(tag => string.Equals(tag, from, StringComparison.OrdinalIgnoreCase) ? to : tag)
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Reads a JSON array of tag strings found by <see cref="TagArrays"/>.
    /// </summary>
    private static List<string> ParseTagArray(string arrayText) =>
        JsonSerializer.Deserialize<List<string>>(arrayText) ?? [];

    /// <summary>
    /// Writes a tag array in the layout of <paramref name="originalArray"/>: each tag after the whitespace that came
    /// before the first tag, and the closing bracket after the whitespace that came before it.
    /// </summary>
    private static string FormatTagArray(string originalArray, List<string> tags)
    {
        var itemSpace = originalArray[1..^1].Length - originalArray[1..^1].TrimStart().Length;
        var closingSpace = originalArray[1..^1].Length - originalArray[1..^1].TrimEnd().Length;
        var itemPrefix = originalArray.Substring(1, itemSpace);
        var closingPrefix = originalArray.Substring(originalArray.Length - 1 - closingSpace, closingSpace);
        return "[" + string.Join(",", tags.Select(tag => itemPrefix + JsonSerializer.Serialize(tag, RepositoryJson))) +
            closingPrefix + "]";
    }

    /// <summary>
    /// Reads a .json file from a directory of the catalog repository; only the file name of <paramref name="file"/> is
    /// used, so it cannot point outside the directory.
    /// </summary>
    /// <exception cref="McpException">The file is not a .json file or does not exist.</exception>
    private async Task<string> ReadAsync(string directory, string file, CancellationToken cancellationToken)
    {
        var path = Path.Combine(FindCatalog(configuration)!, directory, Path.GetFileName(file));
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
        {
            throw new McpException($"'{path}' is not a .json file in the catalog repository. Use list_catalog_files.");
        }
        return await File.ReadAllTextAsync(path, cancellationToken);
    }

    /// <summary>
    /// Saves an export answered by the app (<c>{ fileName, content }</c>) as <c>{directory}/{name}.{kind}.json</c> in the
    /// catalog repository and returns its path.
    /// </summary>
    /// <exception cref="McpException">The file exists and <paramref name="overwrite"/> is false.</exception>
    private async Task<string> SaveAsync(string response, string directory, string kind, bool overwrite,
        CancellationToken cancellationToken)
    {
        using var export = JsonDocument.Parse(response);
        var fileName = export.RootElement.GetProperty("fileName").GetString()!;
        var content = export.RootElement.GetProperty("content").GetString()!;

        var path = Path.Combine(FindCatalog(configuration)!, directory, CatalogFileName(fileName, kind));
        if (File.Exists(path) && !overwrite)
        {
            throw new McpException($"'{path}' already exists. Call again with overwrite true to replace it.");
        }
        await File.WriteAllTextAsync(path, content, cancellationToken);
        return path;
    }

    /// <summary>
    /// The file name the way build_indexes.py renames it: lowercase, spaces and commas become dashes
    /// ("Mono jack socket.part.json" becomes "mono-jack-socket.part.json"). The app names an export without a name
    /// "{kind}.json", which becomes "{kind}.{kind}.json".
    /// </summary>
    private static string CatalogFileName(string fileName, string kind)
    {
        var name = Path.GetFileName(fileName).ToLowerInvariant().Replace(' ', '-').Replace(',', '-');
        return name.EndsWith($".{kind}.json", StringComparison.Ordinal) ? name : $"{Path.GetFileNameWithoutExtension(name)}.{kind}.json";
    }

    /// <summary>
    /// Runs a program and returns its output.
    /// </summary>
    /// <exception cref="McpException">The program is not installed or ends with an error.</exception>
    private static async Task<string> RunAsync(string program, List<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            throw new McpException($"'{program}' is not installed or not on PATH.");
        }

        using var kill = cancellationToken.Register(() => process.Kill(entireProcessTree: true));
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0)
        {
            throw new McpException($"'{program} {arguments[0]}' failed ({process.ExitCode}): {(await error).Trim()} {(await output).Trim()}".Trim());
        }
        return (await output).Trim();
    }

    [DllImport("libc")]
    private static extern uint getuid();

    [DllImport("libc")]
    private static extern uint getgid();

    /// <summary>
    /// A "tags" property and its array of strings ("array" group), written either as a plain array (schemes-index.json)
    /// or as a "$values" array in an object (parts and schemes).
    /// </summary>
    [GeneratedRegex("""
        "tags"\s*:\s*(?:\{[^{}\[\]]*?"\$values"\s*:\s*)?(?<array>\[[^\[\]]*\])
        """)]
    private static partial Regex TagArrays();

}
