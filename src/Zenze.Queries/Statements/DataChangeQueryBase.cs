using System;
using System.Collections.Generic;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Tables;

namespace Zenze.Queries.Statements;

/// <summary>
/// Provides the base class of the queries that change existing rows (UPDATE and DELETE): protection from changing every row, ORDER BY and LIMIT
/// </summary>
/// <typeparam name="TQuery">The concrete query type, returned for fluent method chaining</typeparam>
public abstract class DataChangeQueryBase<TQuery> : FilteredQueryBase<TQuery>
    where TQuery : DataChangeQueryBase<TQuery>
{
    /// <summary>
    /// Holds the columns and expressions of the ORDER BY clause
    /// </summary>
    private readonly List<OrderByColumn> _orderByColumns = [];

    /// <summary>
    /// Holds the maximum number of rows to change, or null for no limit
    /// </summary>
    private long? _limit;

    /// <summary>
    /// Holds whether the query may change every row, without WHERE conditions
    /// </summary>
    private bool _allRowsAllowed;

    /// <summary>
    /// Allows the query to run without WHERE conditions, changing every row of the table: without this call a query with no conditions is refused when it is built
    /// </summary>
    /// <returns>The updated query</returns>
    public TQuery WithoutWhere()
    {
        _allRowsAllowed = true;
        return Self;
    }

    /// <summary>
    /// Adds a column to the order in which rows are changed, to use with <see cref="Limit"/>; supported only by some databases (e.g. MySQL) and only on a single table
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>The updated query</returns>
    public TQuery OrderBy(string columnName, SortDirection direction = SortDirection.Ascending)
    {
        _orderByColumns.Add(new OrderByColumn { ColumnName = columnName, Direction = direction });
        return Self;
    }

    /// <summary>
    /// Adds a mapped column or an expression to the order in which rows are changed, to use with <see cref="Limit"/>; supported only by some databases (e.g. MySQL) and only on a single table
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>The updated query</returns>
    public TQuery OrderBy(ISqlExpression expression, SortDirection direction = SortDirection.Ascending)
    {
        _orderByColumns.Add(new OrderByColumn { Expression = expression, Direction = direction });
        return Self;
    }

    /// <summary>
    /// Changes at most the given number of rows; supported only by some databases (e.g. MySQL) and only on a single table
    /// </summary>
    /// <param name="limit">The maximum number of rows, or null for no limit</param>
    /// <returns>The updated query</returns>
    public TQuery Limit(long? limit)
    {
        _limit = limit;
        return Self;
    }

    /// <inheritdoc />
    internal override TableMapBase? ChangedTable => Tables.Count == 0 ? null : Tables[0].TableMap;

    /// <summary>
    /// Gets whether the query changes more tables, through joins or more tables
    /// </summary>
    private protected bool IsMultiTable => Joins.Count > 0 || Tables.Count > 1;

    /// <summary>
    /// Checks, before writing the query, that it has a table, that the database supports its joins and that it does not change every row by mistake
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <exception cref="InvalidOperationException">Thrown when the query has no table, or no WHERE condition without <see cref="WithoutWhere"/></exception>
    /// <exception cref="NotSupportedException">Thrown when the query changes more tables and the database does not support it</exception>
    private protected void CheckTablesAndFilter(QueryBuildContext ctx)
    {
        if (Tables.Count == 0) throw new InvalidOperationException("The query must have at least one table");
        if (IsMultiTable && !ctx.Dialect.CanJoinInUpdateAndDelete) throw new NotSupportedException($"{ctx.Dialect.GetType().Name} does not support joins or more tables in UPDATE and DELETE: use a subquery in WHERE (EXISTS or IN) instead");
        if (GetWhere().LinkedPredicates.Count == 0 && !_allRowsAllowed) throw new InvalidOperationException("The query has no WHERE condition and would change every row: add a condition, or call WithoutWhere() if that is intended");
    }

    /// <summary>
    /// Gets whether the changed table is named alone after the keyword, with the tables in a FROM clause, because the query has joins, an alias or a hint that the database does not accept there
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <returns>True if the target and the tables are written apart</returns>
    private protected bool IsTargetSeparate(QueryBuildContext ctx) => !ctx.Dialect.CanAliasUpdateAndDelete && (IsMultiTable || Tables[0].Hint != null || (Tables[0].Alias ?? Tables[0].TableMap?.GetAlias()) != null);

    /// <summary>
    /// Writes the changed table, the first, by its alias or its name
    /// </summary>
    /// <param name="ctx">The build context</param>
    private protected void AppendTarget(QueryBuildContext ctx)
    {
        Table target = Tables[0];
        string? alias = target.Alias ?? target.TableMap?.GetAlias();
        ctx.Sql.Append(alias != null ? ctx.Dialect.WrapAlias(alias) : ctx.Dialect.WrapTableName(target.TableMap?.QualifiedName ?? target.TableName ?? string.Empty));
    }

    /// <summary>
    /// Writes the maximum number of rows right after the keyword, where the database has it there, for a single table without ORDER BY
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <returns>True if the limit was written</returns>
    private protected bool AppendTop(QueryBuildContext ctx) => _limit is { } limit && _orderByColumns.Count == 0 && !IsMultiTable && ctx.Dialect.AppendTop(ctx, limit);

    /// <summary>
    /// Writes ORDER BY and LIMIT, if set
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="isTop">Whether the limit was already written by <see cref="AppendTop"/></param>
    /// <exception cref="NotSupportedException">Thrown when the database does not support ORDER BY and LIMIT in UPDATE and DELETE</exception>
    /// <exception cref="InvalidOperationException">Thrown when the query changes more tables, where ORDER BY and LIMIT are not allowed</exception>
    private protected void AppendOrderAndLimit(QueryBuildContext ctx, bool isTop)
    {
        if (isTop) return;
        if (_orderByColumns.Count == 0 && _limit == null) return;
        if (!ctx.Dialect.CanLimitUpdateAndDelete) throw new NotSupportedException($"{ctx.Dialect.GetType().Name} does not support ORDER BY and LIMIT in UPDATE and DELETE");
        if (IsMultiTable) throw new InvalidOperationException("ORDER BY and LIMIT are allowed only in UPDATE and DELETE on a single table");

        if (_orderByColumns.Count > 0)
        {
            ctx.Sql.Append(" ORDER BY ");
            AppendList(ctx, _orderByColumns);
        }
        if (_limit != null) ctx.Dialect.AppendPaging(ctx, _limit, null, hasOrderBy: _orderByColumns.Count > 0);
    }
}
