using System;
using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.TestFixtures;

/// <summary>
/// Provides a sample table map: the table name and one mapped column for each column
/// </summary>
public sealed class FixtureTableMap : TableMapBase, ITableMap<FixtureTableMap>
{
    /// <summary>
    /// Creates the map, with an optional alias and schema; use more instances with different aliases to use the table more times in a query
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema of the table (on MySQL and MariaDB, its database), or null for the default one of the connection</param>
    /// <param name="typeSchemas">The already resolved fixed type schemas, or null to use literal references</param>
    public FixtureTableMap(string? alias = null, string? schema = null, IReadOnlyDictionary<string, string>? typeSchemas = null) : base("template", alias, schema)
    {
        Id = new ColumnMap<int>(this, "id", isPrimaryKey: true, isAutoIncrement: true);
        Name = new ColumnMap<string>(this, "name");
        Notes = new ColumnMap<string?>(this, "notes");
        CreatedAt = new ColumnMap<DateTime>(this, "created_at");
        Status = new ColumnMap<FixtureEnums.Status>(this, "status", FixtureEnums.GetDbValue, isSetOnInsert: true);
        UpdatedAt = new ColumnMap<DateTime>(this, "updated_at", isSetOnInsert: true, isUpdatedOnUpdate: true);
        NameLength = new ColumnMap<int>(this, "name_length", isGenerated: true);
    }

    /// <summary>
    /// Gets the generated default schema reference, or null for the factory default
    /// </summary>
    public static string? DefaultSchema => null;

    /// <summary>
    /// Gets the id column
    /// </summary>
    public ColumnMap<int> Id { get; }

    /// <summary>
    /// Gets the name column
    /// </summary>
    public ColumnMap<string> Name { get; }

    /// <summary>
    /// Gets the notes column
    /// </summary>
    public ColumnMap<string?> Notes { get; }

    /// <summary>
    /// Gets the created_at column
    /// </summary>
    public ColumnMap<DateTime> CreatedAt { get; }

    /// <summary>
    /// Gets the status column
    /// </summary>
    public ColumnMap<FixtureEnums.Status> Status { get; }

    /// <summary>
    /// Gets the updated_at column
    /// </summary>
    public ColumnMap<DateTime> UpdatedAt { get; }

    /// <summary>
    /// Gets the name_length column
    /// </summary>
    public ColumnMap<int> NameLength { get; }

    /// <inheritdoc />
    public static FixtureTableMap Create(string? alias, string? schema) => new(alias, schema);

    /// <inheritdoc />
    protected override IEnumerable<ColumnMapBase> BuildColumns() => [Id, Name, Notes, CreatedAt, Status, UpdatedAt, NameLength];

    /// <inheritdoc />
    protected override IReadOnlyList<ColumnMapBase> BuildPrimaryKey() => [Id];

    /// <inheritdoc />
    public static FixtureTableMap Create(string? alias, string? schema, IReadOnlyDictionary<string, string> typeSchemas) => new(alias, schema, typeSchemas);
}
