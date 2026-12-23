using System;
using System.Text.Json;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Writes and reads the columns that hold an object as JSON, for the generated code of the columns chosen with <c>zenze scaffold --json-column</c>
/// </summary>
public static class JsonColumn
{
    /// <summary>
    /// Holds how the objects become JSON, never null
    /// </summary>
    private static JsonSerializerOptions _options = JsonSerializerOptions.Web;

    /// <summary>
    /// Gets or sets how the objects become JSON, for the whole application: set it once at the start. By default the web rules of .NET: names in camelCase, read ignoring the case.
    /// With Native AOT give options with the source generated context of your types
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when the options are null</exception>
    public static JsonSerializerOptions Options
    {
        get => _options;
        set => _options = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Gets the JSON text of an object, as it is stored in the column
    /// </summary>
    /// <typeparam name="T">The type of the object</typeparam>
    /// <param name="value">The object</param>
    /// <returns>The JSON text</returns>
    public static object? GetDbValue<T>(T value) => JsonSerializer.Serialize(value, _options);

    /// <summary>
    /// Creates an object from the JSON text of the column
    /// </summary>
    /// <typeparam name="T">The type of the object, nullable for a value type, so that the JSON <c>null</c> can be read</typeparam>
    /// <param name="json">The JSON text</param>
    /// <returns>The object, or null for the JSON <c>null</c></returns>
    /// <exception cref="JsonException">Thrown when the text is not JSON of that type</exception>
    public static T? GetValue<T>(string json) => JsonSerializer.Deserialize<T>(json, _options);
}
