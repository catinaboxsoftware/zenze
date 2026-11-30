using System;
using Zenze.Queries.Indexes;
using Zenze.Queries.Mapping;
using Zenze.Queries.Tables;

namespace Zenze.Queries;

/// <summary>
/// A DELETE query, independent of the database: the SQL dialect is chosen only when the query is built
/// </summary>
public sealed class DeleteQuery : DataChangeQueryBase<DeleteQuery>
{
    /// <summary>
    /// Whether the rows the database would refuse to delete are skipped, as the database does it (<see cref="Ignore"/>)
    /// </summary>
    private bool _isIgnore;

    /// <summary>
    /// Adds a table to the FROM clause; rows are deleted from the first table
    /// </summary>
    /// <param name="tableName">The table name, optionally qualified with the schema</param>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="indexHint">The index hints of the table, or null for none; allowed only in a DELETE with joins</param>
    /// <returns>The updated query</returns>
    public DeleteQuery From(string tableName, string? alias = null, IndexHint? indexHint = null)
    {
        AddSourceTable(WithHints(NamedTable((tableName, alias)), indexHint));
        return Self;
    }

    /// <summary>
    /// Adds a mapped table to the FROM clause; its alias is the one of the map instance. Rows are deleted from the first table.
    /// </summary>
    /// <param name="table">The mapped table</param>
    /// <param name="indexHint">The index hints of the table, or null for none; allowed only in a DELETE with joins</param>
    /// <returns>The updated query</returns>
    public DeleteQuery From(ITableMap table, IndexHint? indexHint = null)
    {
        AddSourceTable(WithHints(MappedTable(table), indexHint));
        return Self;
    }

    /// <summary>
    /// Skips the rows the database would refuse to delete, with the native form of the database: <c>DELETE IGNORE</c> on MySQL and MariaDB, which skips the rows
    /// that break a foreign key and turns other errors into warnings; SQLite and PostgreSQL have no such DELETE, and the query is refused when it is built
    /// </summary>
    /// <returns>The updated query</returns>
    public DeleteQuery Ignore()
    {
        _isIgnore = true;
        return Self;
    }

    /// <inheritdoc />
    private protected override void AppendQuery(QueryBuildContext ctx)
    {
        CheckTablesAndFilter(ctx);
        if (!IsMultiTable && Tables[0].IndexHint != null) throw new InvalidOperationException("Index hints are allowed only in a DELETE with joins: the single-table DELETE syntax does not accept them");

        AppendHeader(ctx);
        ctx.Sql.Append("DELETE ");
        AppendHints(ctx);
        if (_isIgnore) ctx.Dialect.AppendDeleteIgnore(ctx);

        //se cambio più tabelle indico prima della FROM quella da cui cancello, la prima, con il suo alias o il suo nome
        if (IsMultiTable)
        {
            Table target = Tables[0];
            string? alias = target.Alias ?? target.TableMap?.Alias;
            ctx.Sql.Append(alias != null ? ctx.Dialect.WrapAlias(alias) : ctx.Dialect.WrapTableName(target.TableMap?.QualifiedName ?? target.TableName ?? string.Empty)).Append(' ');
        }
        ctx.Sql.Append("FROM ");
        AppendTablesAndJoins(ctx);

        AppendWhere(ctx);
        AppendOrderAndLimit(ctx);
    }
}
