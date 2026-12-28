using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Mapping;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents a minimal <see cref="TableMapBase"/> for tests, with columns accessible by name
/// </summary>
public sealed class TestTableMap : TableMapBase
{
    /// <summary>
    /// Holds the columns of the table, by name
    /// </summary>
    private readonly Dictionary<string, ColumnMap<object>> _columns = [];

    /// <summary>
    /// Creates a table with the given columns.
    /// </summary>
    /// <param name="name">The table name</param>
    /// <param name="alias">The table alias, or null for none</param>
    /// <param name="columns">The column names</param>
    public TestTableMap(string name, string? alias, params string[] columns) : base(name, alias)
    {
        foreach (var column in columns)
        {
            _columns[column] = new ColumnMap<object>(this, column);
        }
    }

    /// <summary>
    /// Gets a column by name.
    /// </summary>
    /// <param name="column">The column name</param>
    public ColumnMap<object> this[string column] => _columns[column];

    /// <summary>
    /// Holds the primary key, set by <see cref="SetPrimaryKey"/>
    /// </summary>
    private IReadOnlyList<ColumnMapBase> _primaryKey = [];

    /// <summary>
    /// Sets the primary key.
    /// </summary>
    /// <param name="columns">The names of the key columns, in order</param>
    /// <returns>The same table</returns>
    public TestTableMap SetPrimaryKey(params string[] columns)
    {
        foreach (string column in _columns.Keys.ToArray())
        {
            _columns[column] = new ColumnMap<object>(this, column, isPrimaryKey: columns.Contains(column));
        }
        _primaryKey = [.. columns.Select(column => _columns[column])];
        return this;
    }

    /// <inheritdoc />
    protected override IEnumerable<ColumnMapBase> BuildColumns() => _columns.Values;

    /// <inheritdoc />
    protected override IReadOnlyList<ColumnMapBase> BuildPrimaryKey() => _primaryKey;
}
