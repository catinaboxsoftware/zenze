using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Clauses;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents the window of a window function, the content of <c>OVER (...)</c>:
/// <c>[PARTITION BY ...] [ORDER BY ...] [ROWS|RANGE BETWEEN ... AND ...]</c>.
/// Start it with <see cref="SqlWindow"/> (e.g. <c>SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at")</c>).
/// Instances are immutable: every method returns a new window.
/// </summary>
public class WindowSpec
{
    /// <summary>
    /// Gets the empty window: <c>OVER ()</c>, the whole result
    /// </summary>
    public static WindowSpec Empty { get; } = new([], [], null);

    /// <summary>
    /// Initializes a window with its partitions, order and frame
    /// </summary>
    private WindowSpec(IReadOnlyList<ISqlExpression> partitionBy, IReadOnlyList<(ISqlExpression Expression, SortDirection Direction)> orderBy, string? frame)
    {
        PartitionByItems = partitionBy;
        OrderByItems = orderBy;
        Frame = frame;
    }

    /// <summary>
    /// Gets the expressions dividing the rows into partitions
    /// </summary>
    public IReadOnlyList<ISqlExpression> PartitionByItems { get; }

    /// <summary>
    /// Gets the order of the rows within each partition
    /// </summary>
    public IReadOnlyList<(ISqlExpression Expression, SortDirection Direction)> OrderByItems { get; }

    /// <summary>
    /// Gets the frame clause (e.g. <c>ROWS BETWEEN 6 PRECEDING AND CURRENT ROW</c>), or null for the default frame
    /// </summary>
    public string? Frame { get; }

    /// <summary>
    /// Adds columns dividing the rows into partitions: <c>PARTITION BY ...</c>
    /// </summary>
    /// <param name="columnNames">The column names, optionally qualified</param>
    /// <returns>A new window</returns>
    public WindowSpec PartitionBy(params string[] columnNames) => PartitionBy([.. columnNames.Select(name => (ISqlExpression)new ColumnExpression(name))]);

    /// <summary>
    /// Adds mapped columns or expressions dividing the rows into partitions: <c>PARTITION BY ...</c>
    /// </summary>
    /// <param name="expressions">Mapped columns or expressions</param>
    /// <returns>A new window</returns>
    public WindowSpec PartitionBy(params ISqlExpression[] expressions) => new([.. PartitionByItems, .. expressions], OrderByItems, Frame);

    /// <summary>
    /// Adds a column to the order of the rows within each partition: <c>ORDER BY ...</c>
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>A new window</returns>
    public WindowSpec OrderBy(string columnName, SortDirection direction = SortDirection.Ascending) => OrderBy(new ColumnExpression(columnName), direction);

    /// <summary>
    /// Adds a mapped column or an expression to the order of the rows within each partition: <c>ORDER BY ...</c>
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>A new window</returns>
    public WindowSpec OrderBy(ISqlExpression expression, SortDirection direction = SortDirection.Ascending) => new(PartitionByItems, [.. OrderByItems, (expression, direction)], Frame);

    /// <summary>
    /// Sets a frame counted in rows: <c>ROWS BETWEEN start AND end</c>
    /// (e.g. <c>Rows(WindowFrameBound.Preceding(6), WindowFrameBound.CurrentRow)</c> for a 7-row moving window)
    /// </summary>
    /// <param name="start">The first row of the frame</param>
    /// <param name="end">The last row of the frame</param>
    /// <returns>A new window</returns>
    public WindowSpec Rows(WindowFrameBound start, WindowFrameBound end) => CreateWithFrame("ROWS", start, end);

    /// <summary>
    /// Sets a frame by distance from the value of the current row, according to ORDER BY: <c>RANGE BETWEEN start AND end</c>.
    /// Rows with the same ORDER BY value are always in the frame together.
    /// </summary>
    /// <param name="start">The first bound of the frame</param>
    /// <param name="end">The last bound of the frame</param>
    /// <returns>A new window</returns>
    public WindowSpec Range(WindowFrameBound start, WindowFrameBound end) => CreateWithFrame("RANGE", start, end);

    /// <summary>
    /// Creates a copy of the window with the given frame
    /// </summary>
    private WindowSpec CreateWithFrame(string unit, WindowFrameBound start, WindowFrameBound end) => new(PartitionByItems, OrderByItems, $"{unit} BETWEEN {start} AND {end}");

    /// <summary>
    /// Writes the window in parentheses: <c>(PARTITION BY ... ORDER BY ... ROWS ...)</c>
    /// </summary>
    /// <param name="ctx">The build context</param>
    public void AppendWindow(QueryBuildContext ctx)
    {
        ctx.Sql.Append('(');
        bool needsSpace = false;
        for (int i = 0; i < PartitionByItems.Count; i++)
        {
            ctx.Sql.Append(i == 0 ? "PARTITION BY " : ", ");
            PartitionByItems[i].AppendQueryStub(ctx);
            needsSpace = true;
        }
        for (int i = 0; i < OrderByItems.Count; i++)
        {
            if (i == 0) ctx.Sql.Append(needsSpace ? " ORDER BY " : "ORDER BY ");
            else ctx.Sql.Append(", ");
            OrderByItems[i].Expression.AppendQueryStub(ctx);
            ctx.Sql.Append(OrderByItems[i].Direction == SortDirection.Descending ? " DESC" : " ASC");
            needsSpace = true;
        }
        if (Frame != null) ctx.Sql.Append(needsSpace ? " " : "").Append(Frame);
        ctx.Sql.Append(')');
    }
}
