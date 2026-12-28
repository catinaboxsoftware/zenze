using System;
using System.Collections.Generic;
using System.Threading;
using Zenze.Queries.Dialects;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Represents a mapping of a table in the database, including its name and columns: the base class of the generated table maps, which declare the columns as properties.
/// As you can have multiple mappings for the same table (e.g. in different queries), the table map also includes an optional alias to distinguish between them.
/// What describes the table is read with methods (<see cref="GetName"/>, <see cref="GetSchema"/>, ...) and not with properties, so that it does not take names a column may need (e.g. a <c>name</c> column).
/// One instance has one alias and one schema: to use the same table twice in a query (e.g. a self join, or the same table in two schemas), create two instances.
/// </summary>
/// <param name="name">The table name</param>
/// <param name="alias">The alias, or null for none</param>
/// <param name="schema">The schema of the table (on MySQL and MariaDB, its database), or null for the default one of the connection</param>
/// <param name="hasTriggers">Whether the table has triggers, given by the scaffold on the databases where it matters (SQL Server)</param>
/// <exception cref="ArgumentException">Thrown when the schema is empty or contains a dot, a backslash or a control character</exception>
public abstract class TableMapBase(string name, string? alias, string? schema = null, bool hasTriggers = false) : IQueryStub
{
    /// <summary>
    /// Holds the table name
    /// </summary>
    private readonly string _name = name;

    /// <summary>
    /// Holds the alias, or null for none
    /// </summary>
    private readonly string? _alias = String.IsNullOrWhiteSpace(alias) ? null : alias;

    /// <summary>
    /// Holds the schema, or null for the default one of the connection
    /// </summary>
    private readonly string? _schema = TableMapNames.CheckSchema(schema);

    /// <summary>
    /// Holds the mapped columns, read once from <see cref="BuildColumns"/>
    /// </summary>
    private IReadOnlyList<ColumnMapBase>? _columns;

    /// <summary>
    /// Holds the primary key, read once from <see cref="BuildPrimaryKey"/>
    /// </summary>
    private IReadOnlyList<ColumnMapBase>? _primaryKey;

    /// <summary>
    /// Gets the name of the table in the database
    /// </summary>
    /// <returns>The table name</returns>
    public string GetName() => _name;

    /// <summary>
    /// Gets the schema of the table (on MySQL and MariaDB, its database), or null to use the default one of the connection
    /// </summary>
    /// <returns>The schema, or null</returns>
    public string? GetSchema() => _schema;

    /// <summary>
    /// Gets the alias of the table, if any. The alias belongs to the instance and cannot be overridden in a query:
    /// to use the same table with different aliases (e.g. in a self-join), create one instance per alias.
    /// Mapped columns read it through <see cref="ColumnMapBase.OwningTable"/>.
    /// </summary>
    /// <returns>The alias, or null for none</returns>
    public string? GetAlias() => _alias;

    /// <summary>
    /// Gets whether the table has triggers, for the databases where they change how its rows are read back and counted (SQL Server); false for a map that does not say
    /// </summary>
    /// <returns>Whether the table has triggers</returns>
    public bool GetHasTriggers() => hasTriggers;

    /// <summary>
    /// Gets the column mappings of this table, in the table order
    /// </summary>
    /// <returns>The columns</returns>
    /// <remarks>Read once and kept: when two threads ask at the same time the first list kept is the one both get</remarks>
    public IReadOnlyList<ColumnMapBase> GetColumns()
    {
        IReadOnlyList<ColumnMapBase>? columns = Volatile.Read(ref _columns);
        if (columns == null)
        {
            IReadOnlyList<ColumnMapBase> built = [.. BuildColumns()];
            columns = Interlocked.CompareExchange(ref _columns, built, null) ?? built;
        }
        return columns;
    }

    /// <summary>
    /// Gets the columns of the primary key, in order
    /// </summary>
    /// <returns>The key columns</returns>
    /// <remarks>Read once and kept: when two threads ask at the same time the first list kept is the one both get</remarks>
    public IReadOnlyList<ColumnMapBase> GetPrimaryKey()
    {
        IReadOnlyList<ColumnMapBase>? primaryKey = Volatile.Read(ref _primaryKey);
        if (primaryKey == null)
        {
            IReadOnlyList<ColumnMapBase> built = BuildPrimaryKey();
            primaryKey = Interlocked.CompareExchange(ref _primaryKey, built, null) ?? built;
        }
        return primaryKey;
    }

    /// <summary>
    /// Gets the full table name, with the schema and the alias when they are set (e.g. "Users AS u", "shop.Orders" or "Orders")
    /// </summary>
    /// <param name="dialect">The SQL dialect to use for formatting the table name</param>
    /// <param name="includeAlias">Whether to include the alias in the returned table name</param>
    /// <returns>The full table name, optionally including the alias</returns>
    internal string GetFullTableName(SqlDialectBase dialect, bool includeAlias = true) => includeAlias && _alias != null ? $"{dialect.WrapTableName(this.QualifiedName)} AS {dialect.WrapAlias(_alias)}" : dialect.WrapTableName(this.QualifiedName);

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => ctx.Sql.Append(GetFullTableName(ctx.Dialect));

    /// <summary>
    /// Builds the mapped columns, in the table order
    /// </summary>
    /// <returns>The columns</returns>
    protected abstract IEnumerable<ColumnMapBase> BuildColumns();

    /// <summary>
    /// Builds the columns of the primary key, in order
    /// </summary>
    /// <returns>The key columns</returns>
    protected abstract IReadOnlyList<ColumnMapBase> BuildPrimaryKey();
}
