using System;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents a selected column in a query
/// </summary>
internal class SelectColumn : IQueryStub
{
    /// <summary>
    /// Gets or sets the type of the column, which determines how the column is structured and evaluated
    /// </summary>
    public SelectColumnType ColumnType { get; set; }

    /// <summary>
    /// Gets or sets the raw expression for the column
    /// </summary>
    public string? Raw { get; set; }

    /// <summary>
    /// Gets or sets the name of the column
    /// </summary>
    public string? ColumnName { get; set; }

    /// <summary>
    /// Gets or sets the alias of the column, if any
    /// </summary>
    public string? Alias { get; set; }

    /// <summary>
    /// Gets or sets the table name or alias restricting an <see cref="SelectColumnType.AllColumns"/> column, if any
    /// </summary>
    public string? TableNameOrAlias { get; set; }

    /// <summary>
    /// Gets or sets the table map restricting an <see cref="SelectColumnType.AllColumns"/> column, if any
    /// </summary>
    public TableMapBase? TableMap { get; set; }

    /// <summary>
    /// Gets or sets the SQL expression, for <see cref="SelectColumnType.Expression"/> columns
    /// </summary>
    public ISqlExpression? Expression { get; set; }

    /// <inheritdoc/>
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        switch (ColumnType)
        {
            case SelectColumnType.Raw:
                if (String.IsNullOrEmpty(Raw)) throw new InvalidOperationException("Raw must be set for Raw type column");
                ctx.Sql.Append(Raw);
                break;
            case SelectColumnType.Column:
                if (String.IsNullOrEmpty(ColumnName)) throw new InvalidOperationException("ColumnName must be set for Column type column");
                ctx.Sql.Append(ctx.Dialect.WrapColumnName(ColumnName));
                break;
            case SelectColumnType.Expression:
                if (Expression == null) throw new InvalidOperationException("Expression must be set for Expression type column");
                Expression.AppendQueryStub(ctx);
                break;
            case SelectColumnType.AllColumns:
                if (TableMap != null)
                {
                    //se la tabella ha un alias la referenzio con l'alias, altrimenti con il nome senza "AS ..."
                    ctx.Sql.Append(TableMap.GetAlias() is { } mapAlias && !String.IsNullOrWhiteSpace(mapAlias)
                        ? ctx.Dialect.WrapAlias(mapAlias)
                        : TableMap.GetFullTableName(ctx.Dialect, includeAlias: false)).Append('.');
                }
                else if (!String.IsNullOrWhiteSpace(TableNameOrAlias))
                {
                    ctx.Sql.Append(ctx.Dialect.WrapTableName(TableNameOrAlias)).Append('.');
                }
                ctx.Sql.Append('*');
                return; //"*" non può avere alias
            default:
                throw new InvalidOperationException("Invalid column type");
        }

        if (!String.IsNullOrEmpty(Alias)) ctx.Sql.Append(" AS ").Append(ctx.Dialect.WrapAlias(Alias));
    }
}
