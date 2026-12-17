using System;
using System.Collections.Generic;
using System.Threading;
using Zenze.Queries.Dialects;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Base class of the generated table maps: the table name, an optional alias and the columns, declared as properties by the derived class.
/// <see cref="ITableMap"/> is implemented explicitly, so that its members do not take names a column may need (e.g. a <c>name</c> column).
/// One instance has one alias and one schema: to use the same table twice in a query (e.g. a self join, or the same table in two schemas), create two instances.
/// </summary>
/// <param name="name">The table name</param>
/// <param name="alias">The alias, or null for none</param>
/// <param name="schema">The schema of the table (on MySQL and MariaDB, its database), or null for the default one of the connection</param>
/// <param name="hasTriggers">Whether the table has triggers, given by the scaffold on the databases where it matters (SQL Server)</param>
/// <exception cref="ArgumentException">Thrown when the schema is empty or contains a dot, a backslash or a control character</exception>
public abstract class TableMapBase(string name, string? alias, string? schema = null, bool hasTriggers = false) : ITableMap
{
    /// <summary>
    /// The table name
    /// </summary>
    private readonly string _name = name;

    /// <summary>
    /// The alias, or null for none
    /// </summary>
    private readonly string? _alias = String.IsNullOrWhiteSpace(alias) ? null : alias;

    /// <summary>
    /// The schema, or null for the default one of the connection
    /// </summary>
    private readonly string? _schema = TableMapNames.CheckSchema(schema);

    /// <summary>
    /// The mapped columns, read once from <see cref="GetColumns"/>
    /// </summary>
    private IReadOnlyList<IColumnMap>? _columns;

    /// <summary>
    /// The primary key, read once from <see cref="GetPrimaryKey"/>
    /// </summary>
    private IReadOnlyList<IColumnMap>? _primaryKey;

    /// <inheritdoc />
    string ITableMap.Name => _name;

    /// <inheritdoc />
    string? ITableMap.Alias => _alias;

    /// <inheritdoc />
    string? ITableMap.Schema => _schema;

    /// <inheritdoc />
    bool ITableMap.HasTriggers => hasTriggers;

    /// <inheritdoc />
    /// <remarks>Read once and kept: when two threads ask at the same time the first list kept is the one both get</remarks>
    IEnumerable<IColumnMap> ITableMap.Columns
    {
        get
        {
            IReadOnlyList<IColumnMap>? columns = Volatile.Read(ref _columns);
            if (columns == null)
            {
                IReadOnlyList<IColumnMap> built = [.. GetColumns()];
                columns = Interlocked.CompareExchange(ref _columns, built, null) ?? built;
            }
            return columns;
        }
    }

    /// <inheritdoc />
    /// <remarks>Read once and kept: when two threads ask at the same time the first list kept is the one both get</remarks>
    IReadOnlyList<IColumnMap> ITableMap.PrimaryKey
    {
        get
        {
            IReadOnlyList<IColumnMap>? primaryKey = Volatile.Read(ref _primaryKey);
            if (primaryKey == null)
            {
                IReadOnlyList<IColumnMap> built = GetPrimaryKey();
                primaryKey = Interlocked.CompareExchange(ref _primaryKey, built, null) ?? built;
            }
            return primaryKey;
        }
    }

    /// <inheritdoc />
    string ITableMap.GetFullTableName(SqlDialectBase dialect, bool includeAlias) => includeAlias && _alias != null ? $"{dialect.WrapTableName(((ITableMap)this).QualifiedName)} AS {dialect.WrapAlias(_alias)}" : dialect.WrapTableName(((ITableMap)this).QualifiedName);

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(((ITableMap)this).GetFullTableName(ctx.Dialect));

    /// <summary>
    /// Gets the mapped columns, in the table order
    /// </summary>
    /// <returns>The columns</returns>
    protected abstract IEnumerable<IColumnMap> GetColumns();

    /// <summary>
    /// Gets the columns of the primary key, in order
    /// </summary>
    /// <returns>The key columns</returns>
    protected abstract IReadOnlyList<IColumnMap> GetPrimaryKey();
}
