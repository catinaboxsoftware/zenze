using System.Collections.Generic;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Statements;

namespace Zenze.Providers.MySql;

/// <summary>
/// Represents the MySQL aggregate <c>GROUP_CONCAT([DISTINCT] expr [ORDER BY ...] [SEPARATOR 'sep'])</c>.
/// Instances are immutable: <see cref="OrderBy(string, SortDirection)"/> and <see cref="Separator"/> return a new expression.
/// </summary>
/// <remarks>The result is truncated to <c>group_concat_max_len</c> bytes (1024 by default):
/// raise it with <c>SET SESSION group_concat_max_len = ...</c> when concatenating many values.</remarks>
public class GroupConcatExpression : IUntypedExpression
{
    /// <summary>
    /// Initializes a GROUP_CONCAT expression
    /// </summary>
    /// <param name="argument">The values to concatenate: a mapped column or an expression</param>
    /// <param name="distinct">Whether to concatenate only distinct values</param>
    public GroupConcatExpression(ISqlExpression argument, bool distinct = false) : this(argument, distinct, [], null) { }

    /// <summary>
    /// Initializes the expression with all its parts
    /// </summary>
    private GroupConcatExpression(ISqlExpression argument, bool distinct, IReadOnlyList<(ISqlExpression Expression, SortDirection Direction)> orderBy, string? separator)
    {
        Argument = argument;
        Distinct = distinct;
        OrderByItems = orderBy;
        SeparatorValue = separator;
    }

    /// <summary>
    /// Gets the values to concatenate
    /// </summary>
    public ISqlExpression Argument { get; }

    /// <summary>
    /// Gets whether only distinct values are concatenated
    /// </summary>
    public bool Distinct { get; }

    /// <summary>
    /// Gets the order of the concatenated values
    /// </summary>
    public IReadOnlyList<(ISqlExpression Expression, SortDirection Direction)> OrderByItems { get; }

    /// <summary>
    /// Gets the separator, or null for the default (a comma)
    /// </summary>
    public string? SeparatorValue { get; }

    /// <summary>
    /// Adds a column to the order of the concatenated values
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>A new expression</returns>
    public GroupConcatExpression OrderBy(string columnName, SortDirection direction = SortDirection.Ascending) => OrderBy(SqlExpression.Column(columnName), direction);

    /// <summary>
    /// Adds a mapped column or an expression to the order of the concatenated values
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>A new expression</returns>
    public GroupConcatExpression OrderBy(ISqlExpression expression, SortDirection direction = SortDirection.Ascending) => new(Argument, Distinct, [.. OrderByItems, (expression, direction)], SeparatorValue);

    /// <summary>
    /// Sets the separator between the values (a comma by default). It is written as a string literal, since MySQL does not accept a parameter here.
    /// </summary>
    /// <param name="separator">The separator</param>
    /// <returns>A new expression</returns>
    public GroupConcatExpression Separator(string separator) => new(Argument, Distinct, OrderByItems, separator);

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        ctx.Sql.Append("GROUP_CONCAT(");
        if (Distinct) ctx.Sql.Append("DISTINCT ");
        Argument.AppendQueryStub(ctx);
        for (int i = 0; i < OrderByItems.Count; i++)
        {
            ctx.Sql.Append(i == 0 ? " ORDER BY " : ", ");
            OrderByItems[i].Expression.AppendQueryStub(ctx);
            ctx.Sql.Append(OrderByItems[i].Direction == SortDirection.Descending ? " DESC" : " ASC");
        }
        //scrivo il separatore come letterale con l'escape del dialetto, perché SEPARATOR non accetta parametri
        if (SeparatorValue != null) ctx.Sql.Append(" SEPARATOR ").Append(ctx.Dialect.WrapValue(SeparatorValue));
        ctx.Sql.Append(')');
    }
}
