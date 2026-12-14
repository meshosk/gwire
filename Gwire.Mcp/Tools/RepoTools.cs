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
/// MCP tools for the repo: the local clone of the gwire-parts-catalog repository (the catalog is what the app has
/// loaded). They list, load, and save parts and schemes and manage tags. Registered only when
/// RepoPath in appsettings.json points to a directory with index.json (see <see cref="FindRepo"/>).
/// </summary>
[McpServerToolType]
public partial class RepoTools(GwireAppConnection app, IConfiguration configuration)
{
    /// <summary>
    /// The Docker image of the repository's docker-manager, built (from the cache after the first time) for every
    /// repo_rebuild_indexes.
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

    [McpServerTool(Name = "repo_save_part"),
     Description("Saves a catalog part (loaded in the app) as a file in the parts directory of the repo (the local clone of the parts repository), named like build_indexes.py names the files (lowercase, spaces and commas become dashes). Returns the file path. An existing file is replaced only with overwrite.")]
    public async Task<string> SavePartToCatalog(
        [Description(CommonTools.CatalogIndex)] int catalogIndex,
        [Description("Replace the file when it already exists.")] bool overwrite,
        CancellationToken cancellationToken) =>
        await SaveAsync(await app.CallAsync("export_part", new { catalogIndex }, cancellationToken), "parts", "part", overwrite, cancellationToken);

    [McpServerTool(Name = "repo_save_scheme"),
     Description("Saves the scheme open in the scheme editor as a file in the schemes directory of the repo (the local clone of the parts repository), named like build_indexes.py names the files (lowercase, spaces and commas become dashes). Returns the file path. An existing file is replaced only with overwrite.")]
    public async Task<string> SaveSchemeToCatalog(
        [Description("Replace the file when it already exists.")] bool overwrite,
        CancellationToken cancellationToken) =>
        await SaveAsync(await app.CallAsync("export_scheme", new { }, cancellationToken), "schemes", "scheme", overwrite, cancellationToken);

    [McpServerTool(Name = "repo_list_files", ReadOnly = true),
     Description("Lists files of the repo (the local clone of the parts repository), only these kinds: parts (parts/*.part.json, for repo_load_part), schemes (schemes/*.scheme.json, for repo_load_scheme), and svgs (*.svg under source/ and its subdirectories, as paths relative to source/, usable as svgFile; named by category directory and description, for example svg/capacitors/brown-disc-capacitor.svg). Returns an object with one list per kind.")]
    public Dictionary<string, string[]> ListCatalogFiles(
        [Description("Only this kind: parts, schemes, or svgs. Empty lists all three.")] string? kind,
        [Description("Optional text the path must contain (lowercase comparison).")] string? filter)
    {
        var kinds = new Dictionary<string, Func<string[]>>
        {
            ["parts"] = () => ListFiles("parts", "*.part.json"),
            ["schemes"] = () => ListFiles("schemes", "*.scheme.json"),
            ["svgs"] = () => ListFiles("source", "*.svg", SearchOption.AllDirectories)
        };
        if (kind is not null && !kinds.ContainsKey(kind))
        {
            throw new McpException($"Unknown kind '{kind}'. Use parts, schemes, or svgs.");
        }
        return kinds.Where(entry => kind is null || entry.Key == kind).ToDictionary(entry => entry.Key, entry => entry.Value()
            .Where(path => filter is null || path.ToLowerInvariant().Contains(filter.ToLowerInvariant(), StringComparison.Ordinal))
            .ToArray());
    }

    [McpServerTool(Name = "repo_load_part"),
     Description("Loads a part file from the parts directory of the repo (the local clone of the parts repository) into the catalog (the parts loaded in the app), like importing its JSON in the part editor and saving it locally; it replaces a part with the same Id. Returns the catalogIndex. Use it only for local changes not yet in the catalog; search_parts already covers the catalog.")]
    public async Task<string> LoadPartFromCatalog(
        [Description("File name in the parts directory, as repo_list_files returns it.")] string file,
        CancellationToken cancellationToken) =>
        await app.CallAsync("import_part", new { content = await ReadAsync("parts", file, cancellationToken) }, cancellationToken);

    [McpServerTool(Name = "repo_load_scheme", Destructive = true),
     Description("Opens a scheme file from the schemes directory of the repo (the local clone of the parts repository) in the scheme editor, like importing its JSON. If the open scheme has unsaved changes, the user is asked to confirm in the app. Use it for local changes not yet in the catalog.")]
    public async Task<string> LoadSchemeFromCatalog(
        [Description("File name in the schemes directory, as repo_list_files returns it.")] string file,
        CancellationToken cancellationToken) =>
        await app.CallAsync("import_scheme", new { content = await ReadAsync("schemes", file, cancellationToken) }, cancellationToken);

    [McpServerTool(Name = "repo_tag_exists", ReadOnly = true),
     Description("Tells whether a tag exists in tags.json of the repo (the local clone of the parts repository); the comparison is lowercase. These are the repo tags; parts and schemes in the app accept only the catalog tags from list_tags, which include repo changes only after the repo is pushed and the app reloads the catalog.")]
    public async Task<bool> IfTagExists(
        [Description("The tag.")] string tag,
        CancellationToken cancellationToken) =>
        (await ReadTagsAsync(cancellationToken)).Contains(tag.ToLowerInvariant());

    [McpServerTool(Name = "repo_find_tags", ReadOnly = true),
     Description("Returns the tags in tags.json of the repo (the local clone of the parts repository) that contain the text, or all tags without text; the search and the tags are lowercase. These are the repo tags; parts and schemes in the app accept only the catalog tags from list_tags, which include repo changes only after the repo is pushed and the app reloads the catalog.")]
    public async Task<string[]> FindInTags(
        [Description("The text to find in the tags. Empty returns all tags.")] string? text,
        CancellationToken cancellationToken) =>
        [.. (await ReadTagsAsync(cancellationToken)).Where(tag => tag.Contains((text ?? string.Empty).ToLowerInvariant(), StringComparison.Ordinal))];

    [McpServerTool(Name = "repo_add_tags"),
     Description("Adds tags (lowercase) to tags.json of the repo (the local clone of the parts repository); existing tags are skipped. Returns the added tags. These are the repo tags; parts and schemes in the app accept only the catalog tags from list_tags, which include repo changes only after the repo is pushed and the app reloads the catalog.")]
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

    [McpServerTool(Name = "repo_remove_tags", Destructive = true),
     Description("Removes tags from tags.json of the repo (the local clone of the parts repository). Fails, listing the files, when a part or scheme in the repo still uses one of them. Returns the removed tags.")]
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
                usages.Add($"{Path.GetRelativePath(FindRepo(configuration)!, path)} ({string.Join(", ", used)})");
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

    [McpServerTool(Name = "repo_rename_tag", Destructive = true),
     Description("Renames a tag (the new name lowercase) in tags.json and in every part, scheme, and schemes-index.json of the repo (the local clone of the parts repository); when the new tag exists already, the two merge. Returns the changed files.")]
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
            throw new McpException($"'{from}' is not in tags.json. Use repo_find_tags.");
        }
        var repo = FindRepo(configuration)!;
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
                changed.Add(Path.GetRelativePath(repo, path));
            }
        }
        return [.. changed];
    }

    [McpServerTool(Name = "repo_rebuild_indexes", Destructive = true),
     Description("Runs docker-manager/build_indexes.py of the repo (the local clone of the parts repository) once in Docker: renames the part and scheme files to lowercase (spaces and commas become dashes) and rewrites parts-index.json and schemes-index.json. Returns the script's output. Needs Docker.")]
    public async Task<string> RebuildCatalogIndexes(CancellationToken cancellationToken)
    {
        var repo = FindRepo(configuration)!;
        await RunAsync("docker", ["build", "--quiet", "--tag", ManagerImage, Path.Combine(repo, "docker-manager")],
            cancellationToken);
        List<string> run = ["run", "--rm", "--volume", $"{repo}:/catalog"];
        if (!OperatingSystem.IsWindows())
        {
            // The renamed and written files belong to the user, not to root.
            run.AddRange(["--user", $"{getuid()}:{getgid()}"]);
        }
        return await RunAsync("docker", [.. run, ManagerImage, "python", "/app/build_indexes.py", "--root", "/catalog"],
            cancellationToken);
    }

    /// <summary>
    /// Returns the full path of the repo from RepoPath (relative to the working directory), or null
    /// when it is not set or the directory has no index.json.
    /// </summary>
    public static string? FindRepo(IConfiguration configuration) =>
        configuration["RepoPath"] is { Length: > 0 } path && File.Exists(Path.Combine(Path.GetFullPath(path), "index.json"))
            ? Path.GetFullPath(path)
            : null;

    /// <summary>
    /// Returns the files in a directory of the repo as paths relative to it (with /), sorted.
    /// </summary>
    private string[] ListFiles(string directory, string pattern, SearchOption searchOption = SearchOption.TopDirectoryOnly)
    {
        var path = Path.Combine(FindRepo(configuration)!, directory);
        return Directory.Exists(path)
            ? [.. Directory.EnumerateFiles(path, pattern, searchOption)
                .Select(file => Path.GetRelativePath(path, file).Replace('\\', '/'))
                .Order(StringComparer.OrdinalIgnoreCase)]
            : [];
    }

    /// <summary>
    /// Reads the tags from tags.json in the repo, lowercase.
    /// </summary>
    /// <exception cref="McpException">tags.json does not exist.</exception>
    private async Task<string[]> ReadTagsAsync(CancellationToken cancellationToken) =>
        [.. (await ReadTagFileAsync(cancellationToken)).Select(tag => tag.ToLowerInvariant())];

    /// <summary>
    /// Reads the tags from tags.json in the repo as they are written there.
    /// </summary>
    /// <exception cref="McpException">tags.json does not exist.</exception>
    private async Task<List<string>> ReadTagFileAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(FindRepo(configuration)!, "tags.json");
        if (!File.Exists(path))
        {
            throw new McpException($"'{path}' does not exist.");
        }
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<List<string>>(stream, cancellationToken: cancellationToken) ?? [];
    }

    /// <summary>
    /// Writes tags.json in the repo like the catalog manager saves it: sorted (ordinal, as Python's
    /// sort), in the repository's JSON style, ending with a line break.
    /// </summary>
    private async Task WriteTagFileAsync(List<string> tags, CancellationToken cancellationToken) =>
        await File.WriteAllTextAsync(Path.Combine(FindRepo(configuration)!, "tags.json"),
            JsonSerializer.Serialize(tags.Order(StringComparer.Ordinal), RepositoryJson) + "\n", cancellationToken);

    /// <summary>
    /// The files whose tags repo_rename_tag and repo_remove_tags look at: parts/*.part.json,
    /// schemes/*.scheme.json, and schemes-index.json.
    /// </summary>
    private IEnumerable<string> TaggedFiles()
    {
        var repo = FindRepo(configuration)!;
        return ListFiles("parts", "*.part.json").Select(file => Path.Combine(repo, "parts", file))
            .Concat(ListFiles("schemes", "*.scheme.json").Select(file => Path.Combine(repo, "schemes", file)))
            .Append(Path.Combine(repo, "schemes-index.json"))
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
    /// Reads a .json file from a directory of the repo; only the file name of <paramref name="file"/> is
    /// used, so it cannot point outside the directory.
    /// </summary>
    /// <exception cref="McpException">The file is not a .json file or does not exist.</exception>
    private async Task<string> ReadAsync(string directory, string file, CancellationToken cancellationToken)
    {
        var path = Path.Combine(FindRepo(configuration)!, directory, Path.GetFileName(file));
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
        {
            throw new McpException($"'{path}' is not a .json file in the repo. Use repo_list_files.");
        }
        return await File.ReadAllTextAsync(path, cancellationToken);
    }

    /// <summary>
    /// Saves an export answered by the app (<c>{ fileName, content }</c>) as <c>{directory}/{name}.{kind}.json</c> in the
    /// repo and returns its path.
    /// </summary>
    /// <exception cref="McpException">The file exists and <paramref name="overwrite"/> is false.</exception>
    private async Task<string> SaveAsync(string response, string directory, string kind, bool overwrite,
        CancellationToken cancellationToken)
    {
        using var export = JsonDocument.Parse(response);
        var fileName = export.RootElement.GetProperty("fileName").GetString()!;
        var content = export.RootElement.GetProperty("content").GetString()!;

        var path = Path.Combine(FindRepo(configuration)!, directory, RepoFileName(fileName, kind));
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
    private static string RepoFileName(string fileName, string kind)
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
