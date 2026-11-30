using System.Collections.Generic;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a call to an aggregate function (COUNT, SUM, ...), usable alone (e.g. with GROUP BY) or as a window function:
/// <c>SUM(x)</c> or <c>SUM(x) OVER (...)</c> with <see cref="Over()"/>. Window-only functions (ROW_NUMBER, LAG, ...) are created by the <c>...Over</c> methods of <see cref="SqlExpression"/>.
/// Extension libraries should use it for their own aggregate functions (e.g. MySQL JSON_ARRAYAGG).
/// </summary>
/// <param name="name">The function name (letters, digits, underscores, optionally qualified with dots)</param>
/// <param name="arguments">The arguments</param>
/// <param name="distinct">Whether to write DISTINCT before the arguments (e.g. COUNT(DISTINCT x))</param>
public class AggregateFunctionExpression(string name, IReadOnlyList<ISqlExpression> arguments, bool distinct = false) : FunctionExpression(name, arguments, distinct)
{
    /// <summary>
    /// Turns the function into a window function over the whole result: <c>function OVER ()</c>
    /// </summary>
    /// <returns>The window function</returns>
    public WindowExpression Over() => new(this, WindowSpec.Empty);

    /// <summary>
    /// Turns the function into a window function: <c>function OVER (window)</c>
    /// (e.g. <c>Over(SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at"))</c>)
    /// </summary>
    /// <param name="window">The window, started with <see cref="SqlWindow"/></param>
    /// <returns>The window function</returns>
    public WindowExpression Over(WindowSpec window) => new(this, window);
}
