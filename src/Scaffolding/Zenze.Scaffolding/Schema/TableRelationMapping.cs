using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Reads custom relation paths from JSON without accepting unknown properties or numeric cardinalities
/// </summary>
public static class TableRelationMapping
{
    /// <summary>
    /// Reads an array of ordered relation paths from a file
    /// </summary>
    /// <param name="path">The JSON file path</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The declared paths</returns>
    public static async Task<IReadOnlyList<IReadOnlyList<TableRelation>>> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        JsonSerializerOptions options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true };
        options.Converters.Add(new JsonStringEnumConverter<RelationCardinality>(allowIntegerValues: false));
        await using FileStream stream = File.OpenRead(path);
        TableRelation[][] paths = await JsonSerializer.DeserializeAsync<TableRelation[][]>(stream, options, cancellationToken) ?? throw new JsonException("The relations file must contain an array of paths");
        if (paths.Any(path => path == null || path.Length == 0 || path.Any(step => step == null)))
        {
            throw new JsonException("Every relation path must contain at least one non-null step");
        }
        return paths;
    }
}
