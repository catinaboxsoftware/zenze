using System.Collections.Generic;
using System.Linq;
using Zenze.Queries;
using Zenze.Queries.Dialects;
using Zenze.Queries.Mapping;

namespace Zenze.Tests.Support;

/// <summary>
/// A minimal <see cref="ITableMap"/> for tests, with columns accessible by name
/// </summary>
public sealed class TestTableMap : ITableMap
{
    /// <summary>
    /// Columns of the table, by name
    /// </summary>
    private readonly Dictionary<string, ColumnMap<object>> _columns = [];

    /// <summary>
    /// Creates a table with the given columns.
    /// </summary>
    /// <param name="name">The table name</param>
    /// <param name="alias">The table alias, or null for none</param>
    /// <param name="columns">The column names</param>
    public TestTableMap(string name, string? alias, params string[] columns)
    {
        Name = name;
        Alias = alias;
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
    /// <inheritdoc />
    public string Name { get; }
    /// <inheritdoc />
    public string? Alias { get; }
    /// <inheritdoc />
    public string? Schema { get; init; }
    /// <inheritdoc />
    public IEnumerable<IColumnMap> Columns => _columns.Values;
    /// <inheritdoc />
    public IReadOnlyList<IColumnMap> PrimaryKey { get; private set; } = [];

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
        PrimaryKey = [.. columns.Select(column => _columns[column])];
        return this;
    }

    /// <inheritdoc />
    public string GetFullTableName(SqlDialectBase dialect, bool includeAlias = true) => dialect.WrapTableName(this.QualifiedName) + (includeAlias && Alias != null ? " AS " + dialect.WrapAlias(Alias) : "");

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(GetFullTableName(ctx.Dialect));
}
