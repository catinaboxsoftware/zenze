using System.Collections.Generic;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Statements;

namespace Zenze.Providers.SqlServer;

/// <summary>
/// Represents the SQL Server aggregate <c>STRING_AGG(expr, 'separator') [WITHIN GROUP (ORDER BY ...)]</c>. Instances are immutable: <see cref="OrderBy(string, SortDirection)"/> returns a new expression
/// </summary>
/// <remarks>The result is limited to 8,000 bytes unless the values are of a max type: convert them with <c>SqlExpression.Cast(column, SqlDataType.Text)</c> when they can be longer. SQL Server refuses it with ROLLUP, CUBE and GROUPING SETS</remarks>
public sealed class StringAggExpression : IUntypedExpression
{
    /// <summary>
    /// Holds the values to concatenate
    /// </summary>
    private readonly ISqlExpression _argument;

    /// <summary>
    /// Holds the text between the values
    /// </summary>
    private readonly string _separator;

    /// <summary>
    /// Holds the order of the values, empty for none
    /// </summary>
    private readonly IReadOnlyList<(ISqlExpression Expression, SortDirection Direction)> _orderBy;

    /// <summary>
    /// Creates the expression, without an order
    /// </summary>
    /// <param name="argument">The values to concatenate</param>
    /// <param name="separator">The text between the values</param>
    internal StringAggExpression(ISqlExpression argument, string separator) : this(argument, separator, [])
    {
    }

    /// <summary>
    /// Creates the expression with all its parts
    /// </summary>
    /// <param name="argument">The values to concatenate</param>
    /// <param name="separator">The text between the values</param>
    /// <param name="orderBy">The order of the values</param>
    private StringAggExpression(ISqlExpression argument, string separator, IReadOnlyList<(ISqlExpression Expression, SortDirection Direction)> orderBy)
    {
        _argument = argument;
        _separator = separator;
        _orderBy = orderBy;
    }

    /// <summary>
    /// Adds a column to the order of the concatenated values
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>A new expression</returns>
    public StringAggExpression OrderBy(string columnName, SortDirection direction = SortDirection.Ascending) => OrderBy(SqlExpression.Column(columnName), direction);

    /// <summary>
    /// Adds a mapped column or an expression to the order of the concatenated values
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>A new expression</returns>
    public StringAggExpression OrderBy(ISqlExpression expression, SortDirection direction = SortDirection.Ascending) => new(_argument, _separator, [.. _orderBy, (expression, direction)]);

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        ctx.Sql.Append("STRING_AGG(");
        _argument.AppendQueryStub(ctx);

        //scrivo il separatore come letterale, perché STRING_AGG non accetta un'espressione qualsiasi
        ctx.Sql.Append(", ").Append(ctx.Dialect.WrapValue(_separator)).Append(')');
        for (int i = 0; i < _orderBy.Count; i++)
        {
            ctx.Sql.Append(i == 0 ? " WITHIN GROUP (ORDER BY " : ", ");
            _orderBy[i].Expression.AppendQueryStub(ctx);
            ctx.Sql.Append(_orderBy[i].Direction == SortDirection.Descending ? " DESC" : " ASC");
        }
        if (_orderBy.Count > 0) ctx.Sql.Append(')');
    }
}
