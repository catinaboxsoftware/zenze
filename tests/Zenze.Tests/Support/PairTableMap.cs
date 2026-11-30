using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.Tests.Support;

/// <summary>
/// Map of a test table with a composite primary key, shaped like a generated map
/// </summary>
public sealed class PairTableMap : TableMapBase, ICreatableTableMap<PairTableMap>
{
    /// <summary>
    /// Creates the map
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema, or null for none</param>
    public PairTableMap(string? alias = null, string? schema = null) : base("pair", alias, schema)
    {
        First = new ColumnMap(this, "first", typeof(int));
        Second = new ColumnMap(this, "second", typeof(int));
    }

    /// <summary>
    /// The first key column
    /// </summary>
    public ColumnMap First { get; }

    /// <summary>
    /// The second key column
    /// </summary>
    public ColumnMap Second { get; }

    /// <inheritdoc />
    public static PairTableMap Create(string? alias, string? schema) => new(alias, schema);

    /// <inheritdoc />
    protected override IEnumerable<IColumnMap> GetColumns() => [First, Second];

    /// <inheritdoc />
    protected override IReadOnlyList<IColumnMap> GetPrimaryKey() => [First, Second];
}
