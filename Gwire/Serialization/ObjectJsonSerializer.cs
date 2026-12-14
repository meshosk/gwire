using Gwire.Models;
using Microsoft.AspNetCore.Components.Forms;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gwire.Serialization;

/// <summary>
/// Imports and exports circuit parts as JSON while preserving object references.
/// </summary>
public static class ObjectJsonSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        // Retain support for previously exported, deeply nested files.
        MaxDepth = 1024,
        ReferenceHandler = ReferenceHandler.Preserve
    };

    /// <summary>
    /// Serializes the given object as JSON into the output stream.
    /// </summary>
    /// <typeparam name="T">The object type.</typeparam>
    /// <param name="value">The object to serialize.</param>
    /// <param name="output">The stream that receives the JSON data.</param>
    public static async Task ExportAsync<T>(T value, Stream output)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(output);

        if (value is Circuit circuit)
        {
            await CircuitJsonSerializer.ExportAsync(circuit, output);
            return;
        }

        await JsonSerializer.SerializeAsync(output, value, Options);
    }
/// <summary>
/// Imports an object from a JSON file uploaded by user using file upload input.
/// </summary>
/// <typeparam name="T"></typeparam>
/// <param name="file"></param>
/// <returns></returns>
/// <exception cref="InvalidDataException"></exception>
    public static async Task<T> ImportAsync<T>(IBrowserFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        await using var stream = file.OpenReadStream();
        return await ImportAsync<T>(stream);
    }

    /// <summary>
    /// Imports an object from a JSON stream while preserving object references.
    /// </summary>
    public static async Task<T> ImportAsync<T>(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        try
        {
            if (typeof(T) == typeof(Circuit))
            {
                return (T)(object)await CircuitJsonSerializer.ImportAsync(stream, Options);
            }

            var value = await JsonSerializer.DeserializeAsync<T>(stream, Options)
                ?? throw new InvalidDataException("The JSON file does not contain a part.");

            return value;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The selected file is not valid part JSON.", exception);
        }
    }

    /// <summary>
    /// Returns a safe file name: invalid characters become underscores and ".{kind}.json" is appended.
    /// An empty or whitespace name gives "{kind}.json".
    /// </summary>
    /// <param name="name">The part or scheme name.</param>
    /// <param name="kind">The file kind, for example "part" or "scheme".</param>
    public static string CreateFileName(string name, string kind)
    {
        var safeName = string.Concat(name.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)).Trim();
        return string.IsNullOrWhiteSpace(safeName) ? $"{kind}.json" : $"{safeName}.{kind}.json";
    }
}
