using System;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Tables;

/// <summary>
/// Represents a table in a query, which can be a simple table, a mapped table or a subquery with an alias
/// </summary>
internal class Table : IQueryStub
{
    /// <summary>
    /// Gets or sets the type of the table, which determines how the table is structured and evaluated
    /// </summary>
    public TableType TableType { get; set; }

    /// <summary>
    /// Gets or sets the name of the table
    /// </summary>
    public string? TableName { get; set; }

    /// <summary>
    /// Gets or sets the table map for this table, if it is a mapped table
    /// </summary>
    public TableMapBase? TableMap { get; set; }

    /// <summary>
    /// Gets or sets the alias of the table, if any
    /// </summary>
    public string? Alias { get; set; }

    /// <summary>
    /// Gets or sets the nested query for this table, if it is a subquery
    /// </summary>
    public IQuery? NestedQuery { get; set; }

    /// <summary>
    /// Gets or sets the hint of the table, written after the table name and alias, or null for none
    /// </summary>
    public ITableHint? Hint { get; set; }

    /// <inheritdoc/>
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        if (TableType == TableType.Table)
        {
            if (String.IsNullOrEmpty(TableName)) throw new InvalidOperationException("TableName must be set for Simple type table");
            ctx.Sql.Append(ctx.Dialect.WrapTableName(TableName));
        }
        else if (TableType == TableType.TableMap)
        {
            if (TableMap == null) throw new InvalidOperationException("TableMap must be set for Alias type table");
            //rifiuto un alias esplicito: l'alias di una tabella mappata è quello dell'istanza di TableMapBase
            if (!String.IsNullOrEmpty(Alias)) throw new InvalidOperationException("The alias of a mapped table is defined by its TableMapBase instance: create another instance to use a different alias");
            ((IQueryStub)TableMap).AppendQueryStub(ctx);
        }
        else if (TableType == TableType.NestedQuery)
        {
            if (NestedQuery == null) throw new InvalidOperationException("NestedQuery must be set for Subquery type table");
            ctx.Sql.Append('(');
            NestedQuery.AppendQueryStub(ctx);
            ctx.Sql.Append(')');
        }
        else
        {
            throw new InvalidOperationException("Invalid table type");
        }

        if (!String.IsNullOrEmpty(Alias)) ctx.Sql.Append(" AS ").Append(ctx.Dialect.WrapAlias(Alias));

        //una sottoquery blocca le righe con la propria clausola, quindi non riceve il lock della query che la legge
        ctx.Dialect.AppendTableHints(ctx, Hint, TableType == TableType.NestedQuery ? null : ctx.TableLock);
    }
}