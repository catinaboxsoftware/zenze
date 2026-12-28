using Zenze.Queries.Clauses;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Starts the window of a window function, passed to <see cref="AggregateFunctionExpression.Over(WindowSpec)"/>
/// (e.g. <c>SqlExpression.Sum("o.total").Over(SqlWindow.PartitionBy("o.user_id"))</c>, or with
/// <c>using static Zenze.Queries.Expressions.SqlWindow;</c>: <c>Sum("o.total").Over(PartitionBy("o.user_id"))</c>)
/// </summary>
public static class SqlWindow
{
    /// <summary>
    /// Creates a window starting with <c>PARTITION BY</c> columns
    /// </summary>
    /// <param name="columnNames">The column names, optionally qualified</param>
    public static WindowSpec PartitionBy(params string[] columnNames) => WindowSpec.Empty.PartitionBy(columnNames);

    /// <summary>
    /// Creates a window starting with <c>PARTITION BY</c> mapped columns or expressions
    /// </summary>
    /// <param name="expressions">Mapped columns or expressions</param>
    public static WindowSpec PartitionBy(params ISqlExpression[] expressions) => WindowSpec.Empty.PartitionBy(expressions);

    /// <summary>
    /// Creates a window starting with <c>ORDER BY</c> a column
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="direction">The sort direction</param>
    public static WindowSpec OrderBy(string columnName, SortDirection direction = SortDirection.Ascending) => WindowSpec.Empty.OrderBy(columnName, direction);

    /// <summary>
    /// Creates a window starting with <c>ORDER BY</c> a mapped column or an expression
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="direction">The sort direction</param>
    public static WindowSpec OrderBy(ISqlExpression expression, SortDirection direction = SortDirection.Ascending) => WindowSpec.Empty.OrderBy(expression, direction);

    /// <summary>
    /// Creates a window with only a frame counted in rows: <c>ROWS BETWEEN start AND end</c>
    /// </summary>
    /// <param name="start">The first row of the frame</param>
    /// <param name="end">The last row of the frame</param>
    public static WindowSpec Rows(WindowFrameBound start, WindowFrameBound end) => WindowSpec.Empty.Rows(start, end);

    /// <summary>
    /// Creates a window with only a frame by value distance: <c>RANGE BETWEEN start AND end</c>
    /// </summary>
    /// <param name="start">The first bound of the frame</param>
    /// <param name="end">The last bound of the frame</param>
    public static WindowSpec Range(WindowFrameBound start, WindowFrameBound end) => WindowSpec.Empty.Range(start, end);
}
