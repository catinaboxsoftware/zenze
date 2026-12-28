using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a window function: <c>function OVER (window)</c>.
/// Created by <see cref="AggregateFunctionExpression.Over(WindowSpec)"/> for aggregates (e.g. <c>SqlExpression.Sum("o.total").Over(SqlWindow.PartitionBy("o.user_id"))</c>)
/// and by the <c>...Over</c> methods of <see cref="SqlExpression"/> for window-only functions (e.g. <c>SqlExpression.RowNumberOver(SqlWindow.OrderBy("o.id"))</c>).
/// </summary>
/// <remarks>Window functions are allowed only in SELECT and ORDER BY: to filter on them (e.g. ROW_NUMBER() = 1),
/// select them in a subquery or common table expression and filter in the outer query.</remarks>
public class WindowExpression : IUntypedExpression
{
    /// <summary>
    /// Initializes a window function. Internal, so that only aggregate and window-only functions can get a window.
    /// </summary>
    /// <param name="function">The function computed over the window</param>
    /// <param name="window">The window</param>
    internal WindowExpression(FunctionExpression function, WindowSpec window)
    {
        Function = function;
        Window = window;
    }

    /// <summary>
    /// Gets the function computed over the window
    /// </summary>
    public FunctionExpression Function { get; }

    /// <summary>
    /// Gets the window
    /// </summary>
    public WindowSpec Window { get; }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        Function.AppendTo(ctx);
        ctx.Sql.Append(" OVER ");
        Window.AppendWindow(ctx);
    }
}
