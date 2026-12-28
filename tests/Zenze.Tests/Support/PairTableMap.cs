using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents the map of a test table with a composite primary key, shaped like a generated map
/// </summary>
public sealed class PairTableMap : TableMapBase, ITableMap<PairTableMap>
{
    /// <summary>
    /// Creates the map
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema, or null for none</param>
    public PairTableMap(string? alias = null, string? schema = null) : base("pair", alias, schema)
    {
        First = new ColumnMap<int>(this, "first", isPrimaryKey: true);
        Second = new ColumnMap<int>(this, "second", isPrimaryKey: true);
    }

    /// <summary>
    /// Gets the first key column
    /// </summary>
    public ColumnMap<int> First { get; }

    /// <summary>
    /// Gets the second key column
    /// </summary>
    public ColumnMap<int> Second { get; }

    /// <inheritdoc />
    public static PairTableMap Create(string? alias, string? schema) => new(alias, schema);

    /// <inheritdoc />
    protected override IEnumerable<ColumnMapBase> BuildColumns() => [First, Second];

    /// <inheritdoc />
    protected override IReadOnlyList<ColumnMapBase> BuildPrimaryKey() => [First, Second];
}
