using System;
using Zenze.Queries.Mapping;
using Zenze.Queries.Tables;

namespace Zenze.Queries;

/// <summary>
/// A DELETE query, independent of the database: the SQL dialect is chosen only when the query is built
/// </summary>
public sealed class DeleteQuery : DataChangeQueryBase<DeleteQuery>
{
    /// <summary>
    /// The modifier written after the statement keyword, or null for none (<see cref="SetModifier"/>)
    /// </summary>
    private IStatementModifier? _modifier;

    /// <summary>
    /// Adds a table to the FROM clause; rows are deleted from the first table
    /// </summary>
    /// <param name="tableName">The table name, optionally qualified with the schema</param>
    /// <param name="alias">The alias, or null for none</param>
    /// <returns>The updated query</returns>
    public DeleteQuery From(string tableName, string? alias = null)
    {
        AddSourceTable(NamedTable((tableName, alias)));
        return Self;
    }

    /// <summary>
    /// Adds a mapped table to the FROM clause; its alias is the one of the map instance. Rows are deleted from the first table.
    /// </summary>
    /// <param name="table">The mapped table</param>
    /// <returns>The updated query</returns>
    public DeleteQuery From(ITableMap table)
    {
        AddSourceTable(MappedTable(table));
        return Self;
    }

    /// <summary>
    /// Sets the modifier written after the DELETE keyword, such as the one that skips the rows the database would refuse to delete (<c>Ignore()</c> with Zenze.Providers.MySql)
    /// </summary>
    /// <param name="modifier">The modifier, or null for none</param>
    /// <returns>The updated query</returns>
    public DeleteQuery SetModifier(IStatementModifier? modifier)
    {
        _modifier = modifier;
        return Self;
    }

    /// <inheritdoc />
    private protected override void AppendQuery(QueryBuildContext ctx)
    {
        CheckTablesAndFilter(ctx);
        if (!IsMultiTable && Tables[0].Hint != null) throw new InvalidOperationException("Table hints are allowed only in a DELETE with joins: the single-table DELETE syntax does not accept them");

        AppendHeader(ctx);
        ctx.Sql.Append("DELETE ");
        AppendHints(ctx);
        _modifier?.Append(ctx);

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
