using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents the map of a test table without a primary key, which the crudder refuses
/// </summary>
public sealed class NoKeyTableMap : TableMapBase, ITableMap<NoKeyTableMap>
{
    /// <summary>
    /// Creates the map
    /// </summary>
    /// <param name="alias">The alias of the table, or null for none</param>
    /// <param name="schema">The schema of the table, or null for the default one</param>
    public NoKeyTableMap(string? alias = null, string? schema = null) : base("no_key", alias, schema)
    {
        Message = new ColumnMap<string>(this, "message");
    }

    /// <summary>
    /// Gets the only column
    /// </summary>
    public ColumnMap<string> Message { get; }

    /// <inheritdoc />
    public static NoKeyTableMap Create(string? alias, string? schema) => new(alias, schema);

    /// <inheritdoc />
    protected override IEnumerable<ColumnMapBase> BuildColumns() => [Message];

    /// <inheritdoc />
    protected override IReadOnlyList<ColumnMapBase> BuildPrimaryKey() => [];
}
