#pragma warning disable IDE0005
using System;
using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.Scaffolding.Templates;

/// <summary>
/// Represents the common structure of a generated table map
/// </summary>
internal sealed class TemplateTableMap : TableMapBase, ITableMap<TemplateTableMap>
{
    /// <inheritdoc />
    public static TemplateTableMap Create(string? alias, string? schema) => new(alias, schema);

    /// <inheritdoc />
    public static TemplateTableMap Create(string? alias, string? schema, IReadOnlyDictionary<string, string> typeSchemas) => new(alias, schema, typeSchemas);

    #region SchemaMembers

    /// <summary>
    /// Gets the example schema reference replaced during scaffolding
    /// </summary>
    public static string? DefaultSchema => null;

    /// <summary>
    /// Creates the map of the example table
    /// </summary>
    public TemplateTableMap(string? alias = null, string? schema = null, IReadOnlyDictionary<string, string>? typeSchemas = null) : base("template", alias, schema)
    {
        Id = new(this, "id", isPrimaryKey: true);
    }

    /// <summary>
    /// Gets the example primary key column
    /// </summary>
    public ColumnMap<int> Id { get; }

    /// <inheritdoc />
    protected override IEnumerable<ColumnMapBase> BuildColumns() => [Id];

    /// <inheritdoc />
    protected override IReadOnlyList<ColumnMapBase> BuildPrimaryKey() => [Id];

    #endregion
}
