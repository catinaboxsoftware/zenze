using System;
using System.Globalization;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a bound of a window frame (e.g. <c>UNBOUNDED PRECEDING</c>, <c>3 PRECEDING</c>, <c>CURRENT ROW</c>)
/// </summary>
public readonly record struct WindowFrameBound
{
    /// <summary>
    /// Holds the SQL text of the bound
    /// </summary>
    private readonly string _sql;

    /// <summary>
    /// Initializes a bound from its SQL text
    /// </summary>
    private WindowFrameBound(string sql) => _sql = sql;

    /// <summary>
    /// Gets the first row of the partition: <c>UNBOUNDED PRECEDING</c>
    /// </summary>
    public static WindowFrameBound UnboundedPreceding { get; } = new("UNBOUNDED PRECEDING");

    /// <summary>
    /// Gets the current row: <c>CURRENT ROW</c>
    /// </summary>
    public static WindowFrameBound CurrentRow { get; } = new("CURRENT ROW");

    /// <summary>
    /// Gets the last row of the partition: <c>UNBOUNDED FOLLOWING</c>
    /// </summary>
    public static WindowFrameBound UnboundedFollowing { get; } = new("UNBOUNDED FOLLOWING");

    /// <summary>
    /// Creates the bound at a number of rows (ROWS) or a value distance (RANGE) before the current row: <c>n PRECEDING</c>
    /// </summary>
    /// <param name="offset">The offset, zero or positive</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the offset is negative</exception>
    public static WindowFrameBound Preceding(long offset) => new($"{CheckOffset(offset)} PRECEDING");

    /// <summary>
    /// Creates the bound at a number of rows (ROWS) or a value distance (RANGE) after the current row: <c>n FOLLOWING</c>
    /// </summary>
    /// <param name="offset">The offset, zero or positive</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the offset is negative</exception>
    public static WindowFrameBound Following(long offset) => new($"{CheckOffset(offset)} FOLLOWING");

    /// <summary>
    /// Gets the SQL text of the bound
    /// </summary>
    public override string ToString() => _sql ?? throw new InvalidOperationException("Uninitialized window frame bound: use the static members");

    /// <summary>
    /// Checks that an offset is not negative and formats it
    /// </summary>
    private static string CheckOffset(long offset) => offset >= 0 ? offset.ToString(CultureInfo.InvariantCulture) : throw new ArgumentOutOfRangeException(nameof(offset), offset, "The offset of a window frame bound cannot be negative");
}
