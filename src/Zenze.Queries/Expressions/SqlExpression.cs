using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Creates SQL expressions to use as operands in SELECT columns, predicates, ORDER BY and GROUP BY
/// (e.g. <c>GetHaving().AddComparison(SqlExpression.Count(), 10, Operator.GreaterThan)</c>).
/// </summary>
/// <remarks>
/// <para>Arguments: a <see cref="string"/> argument in a column position is a column name; an <see cref="ISqlExpression"/> argument
/// (an <see cref="IColumnMap"/>, another expression, ...) is written as-is. Where a method takes values (<see cref="object"/> parameters),
/// an <see cref="ISqlExpression"/> is written as-is, an <see cref="IQuery"/> as a subquery, anything else as a parameter.</para>
/// <para>Functions whose syntax differs between databases (<see cref="Concat(string[])"/>, <see cref="Length(string)"/>,
/// <see cref="Substring(string, int, int?)"/>, ...) are written by the dialect.</para>
/// <para>Database-specific functions are added by the dialect packages as static extension members
/// (<c>extension(SqlExpression) { ... }</c>), so they are called the same way: <c>SqlExpression.JsonExtract(...)</c>.</para>
/// </remarks>
public static class SqlExpression
{
    /// <summary>
    /// The asterisk of COUNT(*)
    /// </summary>
    private static readonly RawExpression _star = new("*");

    #region Aggregates

    /// <summary>
    /// COUNT(*): the number of rows
    /// </summary>
    public static AggregateFunctionExpression Count() => new AggregateFunctionExpression(SqlFunctionNames.COUNT, [_star]);
    /// <summary>
    /// COUNT(column): the number of non-NULL values, or of distinct values
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="distinct">Whether to count only distinct values (COUNT(DISTINCT column))</param>
    public static AggregateFunctionExpression Count(string columnName, bool distinct = false) => AggregateCall(SqlFunctionNames.COUNT, Col(columnName), distinct);
    /// <summary>
    /// COUNT(expression): the number of non-NULL values, or of distinct values
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="distinct">Whether to count only distinct values (COUNT(DISTINCT expression))</param>
    public static AggregateFunctionExpression Count(ISqlExpression argument, bool distinct = false) => AggregateCall(SqlFunctionNames.COUNT, argument, distinct);

    /// <summary>
    /// Creates a COUNT call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="distinct">Whether to aggregate distinct values</param>
    public static AggregateFunctionExpression Count(IColumnMap column, bool distinct = false) => Count((ISqlExpression)column, distinct);

    /// <summary>
    /// SUM(column)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="distinct">Whether to sum only distinct values</param>
    public static AggregateFunctionExpression Sum(string columnName, bool distinct = false) => AggregateCall(SqlFunctionNames.SUM, Col(columnName), distinct);
    /// <summary>
    /// SUM(expression)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="distinct">Whether to sum only distinct values</param>
    public static AggregateFunctionExpression Sum(ISqlExpression argument, bool distinct = false) => AggregateCall(SqlFunctionNames.SUM, argument, distinct);

    /// <summary>
    /// Creates a SUM call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="distinct">Whether to aggregate distinct values</param>
    public static AggregateFunctionExpression Sum(IColumnMap column, bool distinct = false) => Sum((ISqlExpression)column, distinct);

    /// <summary>
    /// AVG(column)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="distinct">Whether to average only distinct values</param>
    public static AggregateFunctionExpression Avg(string columnName, bool distinct = false) => AggregateCall(SqlFunctionNames.AVG, Col(columnName), distinct);
    /// <summary>
    /// AVG(expression)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="distinct">Whether to average only distinct values</param>
    public static AggregateFunctionExpression Avg(ISqlExpression argument, bool distinct = false) => AggregateCall(SqlFunctionNames.AVG, argument, distinct);

    /// <summary>
    /// Creates an AVG call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="distinct">Whether to aggregate distinct values</param>
    public static AggregateFunctionExpression Avg(IColumnMap column, bool distinct = false) => Avg((ISqlExpression)column, distinct);

    /// <summary>
    /// MIN(column)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static AggregateFunctionExpression Min(string columnName) => AggregateCall(SqlFunctionNames.MIN, Col(columnName));
    /// <summary>
    /// MIN(expression)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static AggregateFunctionExpression Min(ISqlExpression argument) => AggregateCall(SqlFunctionNames.MIN, argument);

    /// <summary>
    /// Creates a MIN call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static AggregateFunctionExpression Min(IColumnMap column) => Min((ISqlExpression)column);

    /// <summary>
    /// MAX(column)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static AggregateFunctionExpression Max(string columnName) => AggregateCall(SqlFunctionNames.MAX, Col(columnName));
    /// <summary>
    /// MAX(expression)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static AggregateFunctionExpression Max(ISqlExpression argument) => AggregateCall(SqlFunctionNames.MAX, argument);

    /// <summary>
    /// Creates a MAX call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static AggregateFunctionExpression Max(IColumnMap column) => Max((ISqlExpression)column);


    /// <summary>
    /// GROUPING(columns): 1 in the super-aggregate rows added by <c>WithRollup()</c> where the column is rolled up, 0 otherwise,
    /// to tell a subtotal row from a real NULL value (e.g. <c>Case().When(w => w.AddComparison(Grouping("u.country"), 1), "Totale")</c>).
    /// With more columns, a bit mask. Requires MySQL 8.0.
    /// </summary>
    /// <param name="columnNames">The GROUP BY column names, at least one</param>
    public static FunctionExpression Grouping(params string[] columnNames) => columnNames.Length > 0 ? new(SqlFunctionNames.GROUPING, [.. columnNames.Select(Col)]) : throw new ArgumentException("At least one column is required", nameof(columnNames));

    /// <summary>
    /// GROUPING(expressions): 1 in the super-aggregate rows added by <c>WithRollup()</c> where the expression is rolled up, 0 otherwise.
    /// With more expressions, a bit mask. Requires MySQL 8.0.
    /// </summary>
    /// <param name="expressions">The GROUP BY mapped columns or expressions, at least one</param>
    public static FunctionExpression Grouping(params ISqlExpression[] expressions) => expressions.Length > 0 ? new(SqlFunctionNames.GROUPING, expressions) : throw new ArgumentException("At least one expression is required", nameof(expressions));

    /// <summary>
    /// Creates a GROUPING call on mapped columns
    /// </summary>
    /// <param name="columns">The mapped columns, in argument order</param>
    public static FunctionExpression Grouping(params IColumnMap[] columns) => Grouping((ISqlExpression[])columns);

    #endregion

    #region NULL handling

    /// <summary>
    /// COALESCE(column, fallback1, ...): the first non-NULL value (e.g. <c>Coalesce("u.nickname", "anonymous")</c>)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="fallbacks">The values used when the column is NULL, in order: expressions and mapped columns are written as-is, anything else as a parameter</param>
    public static FunctionExpression Coalesce(string columnName, params object?[] fallbacks) => Coalesce(Col(columnName), fallbacks);
    /// <summary>
    /// COALESCE(expression, fallback1, ...): the first non-NULL value
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="fallbacks">The values used when the first argument is NULL, in order: expressions and mapped columns are written as-is, anything else as a parameter</param>
    public static FunctionExpression Coalesce(ISqlExpression argument, params object?[] fallbacks) => new FunctionExpression(SqlFunctionNames.COALESCE, [argument, .. (fallbacks ?? [null]).Select(Arg)]);

    /// <summary>
    /// Creates a COALESCE call with fallback values converted by the mapped column
    /// </summary>
    /// <typeparam name="T">The .NET type of the column values</typeparam>
    /// <param name="column">The mapped column</param>
    /// <param name="fallbacks">The fallback values, in order; a null array supplies one SQL NULL</param>
    public static FunctionExpression Coalesce<T>(ColumnMap<T> column, params T[]? fallbacks) => new FunctionExpression(SqlFunctionNames.COALESCE, [column, .. (fallbacks == null ? new[] { Arg(null) } : fallbacks.Select(value => Arg(column.GetDbValue(value))))]);

    /// <summary>
    /// NULLIF(column, value): NULL when the column equals the value, the column otherwise (e.g. <c>NullIf("u.nickname", "")</c>)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="value">The value: an expression or mapped column is written as-is, anything else as a parameter</param>
    public static FunctionExpression NullIf(string columnName, object? value) => NullIf(Col(columnName), value);
    /// <summary>
    /// NULLIF(expression, value): NULL when the expression equals the value, the expression otherwise
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="value">The value: an expression or mapped column is written as-is, anything else as a parameter</param>
    public static FunctionExpression NullIf(ISqlExpression argument, object? value) => new FunctionExpression(SqlFunctionNames.NULLIF, [argument, Arg(value)]);

    /// <summary>
    /// Creates a NULLIF call with a value converted by the mapped column
    /// </summary>
    /// <typeparam name="T">The .NET type of the column values</typeparam>
    /// <param name="column">The mapped column</param>
    /// <param name="value">The value compared with the column</param>
    public static FunctionExpression NullIf<T>(ColumnMap<T> column, T value) => new FunctionExpression(SqlFunctionNames.NULLIF, [column, Arg(column.GetDbValue(value))]);

    #endregion

    #region Strings

    /// <summary>
    /// String concatenation of columns, written by the dialect (<c>a || b</c> in standard SQL, <c>CONCAT(a, b)</c> in MySQL)
    /// </summary>
    /// <param name="columnNames">The column names, optionally qualified</param>
    public static FunctionExpression Concat(params string[] columnNames) => new FunctionExpression(SqlFunctionNames.CONCAT, [.. columnNames.Select(Col)]);

    /// <summary>
    /// Creates a CONCAT call without arguments
    /// </summary>
    public static FunctionExpression Concat() => new FunctionExpression(SqlFunctionNames.CONCAT, []);
    /// <summary>
    /// String concatenation, written by the dialect (<c>a || b</c> in standard SQL, <c>CONCAT(a, b)</c> in MySQL)
    /// (e.g. <c>Concat(Column("u.first_name"), Value(" "), Column("u.last_name"))</c>)
    /// </summary>
    /// <param name="arguments">The arguments: mapped columns or expressions</param>
    public static FunctionExpression Concat(params ISqlExpression[] arguments) => new FunctionExpression(SqlFunctionNames.CONCAT, arguments);

    /// <summary>
    /// Creates a CONCAT call on mapped columns
    /// </summary>
    /// <param name="columns">The mapped columns, in argument order</param>
    public static FunctionExpression Concat(params IColumnMap[] columns) => Concat((ISqlExpression[])columns);

    /// <summary>
    /// Length in characters, written by the dialect (<c>CHAR_LENGTH(x)</c> in standard SQL and MySQL)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Length(string columnName) => Function(SqlFunctionNames.LENGTH, Col(columnName));
    /// <summary>
    /// Length in characters, written by the dialect (<c>CHAR_LENGTH(x)</c> in standard SQL and MySQL)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Length(ISqlExpression argument) => Function(SqlFunctionNames.LENGTH, argument);

    /// <summary>
    /// Creates a LENGTH call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Length(IColumnMap column) => Length((ISqlExpression)column);

    /// <summary>
    /// Substring, written by the dialect (<c>SUBSTRING(x FROM start FOR length)</c> in standard SQL, <c>SUBSTRING(x, start, length)</c> in MySQL)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="start">The position of the first character, starting from 1</param>
    /// <param name="length">The number of characters, or null for the rest of the string</param>
    public static FunctionExpression Substring(string columnName, int start, int? length = null) => Substring(Col(columnName), start, length);
    /// <summary>
    /// Substring, written by the dialect (<c>SUBSTRING(x FROM start FOR length)</c> in standard SQL, <c>SUBSTRING(x, start, length)</c> in MySQL)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="start">The position of the first character, starting from 1</param>
    /// <param name="length">The number of characters, or null for the rest of the string</param>
    public static FunctionExpression Substring(ISqlExpression argument, int start, int? length = null) => new FunctionExpression(SqlFunctionNames.SUBSTRING, length == null ? [argument, Int(start)] : [argument, Int(start), Int(length.Value)]);

    /// <summary>
    /// Creates a SUBSTRING call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="start">The one-based start position</param>
    /// <param name="length">The number of characters, or null for the remainder</param>
    public static FunctionExpression Substring(IColumnMap column, int start, int? length = null) => Substring((ISqlExpression)column, start, length);

    /// <summary>
    /// UPPER(column)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Upper(string columnName) => Function(SqlFunctionNames.UPPER, Col(columnName));
    /// <summary>
    /// UPPER(expression)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Upper(ISqlExpression argument) => Function(SqlFunctionNames.UPPER, argument);

    /// <summary>
    /// Creates a UPPER call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Upper(IColumnMap column) => Upper((ISqlExpression)column);

    /// <summary>
    /// LOWER(column)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Lower(string columnName) => Function(SqlFunctionNames.LOWER, Col(columnName));
    /// <summary>
    /// LOWER(expression)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Lower(ISqlExpression argument) => Function(SqlFunctionNames.LOWER, argument);

    /// <summary>
    /// Creates a LOWER call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Lower(IColumnMap column) => Lower((ISqlExpression)column);

    /// <summary>
    /// TRIM(column): removes leading and trailing spaces
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Trim(string columnName) => Function(SqlFunctionNames.TRIM, Col(columnName));
    /// <summary>
    /// TRIM(expression): removes leading and trailing spaces
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Trim(ISqlExpression argument) => Function(SqlFunctionNames.TRIM, argument);

    /// <summary>
    /// Creates a TRIM call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Trim(IColumnMap column) => Trim((ISqlExpression)column);

    #endregion

    #region Numbers

    /// <summary>
    /// ABS(column)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Abs(string columnName) => Function(SqlFunctionNames.ABS, Col(columnName));
    /// <summary>
    /// ABS(expression)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Abs(ISqlExpression argument) => Function(SqlFunctionNames.ABS, argument);

    /// <summary>
    /// Creates an ABS call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Abs(IColumnMap column) => Abs((ISqlExpression)column);

    /// <summary>
    /// ROUND(column, decimals)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="decimals">The number of decimal places</param>
    public static FunctionExpression Round(string columnName, int decimals = 0) => Round(Col(columnName), decimals);
    /// <summary>
    /// ROUND(expression, decimals)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="decimals">The number of decimal places</param>
    public static FunctionExpression Round(ISqlExpression argument, int decimals = 0) => new FunctionExpression(SqlFunctionNames.ROUND, [argument, Int(decimals)]);

    /// <summary>
    /// Creates a ROUND call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="decimals">The number of decimal places</param>
    public static FunctionExpression Round(IColumnMap column, int decimals = 0) => Round((ISqlExpression)column, decimals);

    #endregion

    #region Dates

    /// <summary>
    /// CURRENT_TIMESTAMP: the current date and time
    /// </summary>
    public static FunctionExpression CurrentTimestamp() => new FunctionExpression(SqlFunctionNames.CURRENT_TIMESTAMP, []);
    /// <summary>
    /// CURRENT_DATE: the current date
    /// </summary>
    public static FunctionExpression CurrentDate() => new FunctionExpression(SqlFunctionNames.CURRENT_DATE, []);

    /// <summary>
    /// YEAR(column): the year of a date or timestamp column, as an integer
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Year(string columnName) => Function(SqlFunctionNames.YEAR, Col(columnName));
    /// <summary>
    /// YEAR(expression): the year of a date or timestamp expression, as an integer
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Year(ISqlExpression argument) => Function(SqlFunctionNames.YEAR, argument);
    /// <summary>
    /// Creates a YEAR call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Year(IColumnMap column) => Year((ISqlExpression)column);

    /// <summary>
    /// MONTH(column): the month of a date or timestamp column, as an integer
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Month(string columnName) => Function(SqlFunctionNames.MONTH, Col(columnName));
    /// <summary>
    /// MONTH(expression): the month of a date or timestamp expression, as an integer
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Month(ISqlExpression argument) => Function(SqlFunctionNames.MONTH, argument);
    /// <summary>
    /// Creates a MONTH call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Month(IColumnMap column) => Month((ISqlExpression)column);

    /// <summary>
    /// DAY(column): the day of a date or timestamp column, as an integer
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Day(string columnName) => Function(SqlFunctionNames.DAY, Col(columnName));
    /// <summary>
    /// DAY(expression): the day of a date or timestamp expression, as an integer
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Day(ISqlExpression argument) => Function(SqlFunctionNames.DAY, argument);
    /// <summary>
    /// Creates a DAY call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Day(IColumnMap column) => Day((ISqlExpression)column);

    /// <summary>
    /// HOUR(column): the hour of a date or timestamp column, as an integer
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Hour(string columnName) => Function(SqlFunctionNames.HOUR, Col(columnName));
    /// <summary>
    /// HOUR(expression): the hour of a date or timestamp expression, as an integer
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Hour(ISqlExpression argument) => Function(SqlFunctionNames.HOUR, argument);
    /// <summary>
    /// Creates a HOUR call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Hour(IColumnMap column) => Hour((ISqlExpression)column);

    /// <summary>
    /// MINUTE(column): the minute of a date or timestamp column, as an integer
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Minute(string columnName) => Function(SqlFunctionNames.MINUTE, Col(columnName));
    /// <summary>
    /// MINUTE(expression): the minute of a date or timestamp expression, as an integer
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Minute(ISqlExpression argument) => Function(SqlFunctionNames.MINUTE, argument);
    /// <summary>
    /// Creates a MINUTE call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Minute(IColumnMap column) => Minute((ISqlExpression)column);

    /// <summary>
    /// SECOND(column): the second of a date or timestamp column, as an integer
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static FunctionExpression Second(string columnName) => Function(SqlFunctionNames.SECOND, Col(columnName));
    /// <summary>
    /// SECOND(expression): the second of a date or timestamp expression, as an integer
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    public static FunctionExpression Second(ISqlExpression argument) => Function(SqlFunctionNames.SECOND, argument);
    /// <summary>
    /// Creates a SECOND call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public static FunctionExpression Second(IColumnMap column) => Second((ISqlExpression)column);

    #endregion

    #region Window functions

    //espongo le funzioni solo di finestra (ROW_NUMBER, LAG, ...) come metodi ...Over, perché senza OVER non sono valide

    /// <summary>
    /// ROW_NUMBER() OVER (window): the number of the row within its partition, starting from 1
    /// </summary>
    /// <param name="window">The window (e.g. <c>SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at")</c>), or null for <c>OVER ()</c></param>
    public static WindowExpression RowNumberOver(WindowSpec? window = null) => Over(SqlFunctionNames.ROW_NUMBER, [], window);
    /// <summary>
    /// RANK() OVER (window): the rank of the row within its partition, with gaps after ties (1, 1, 3)
    /// </summary>
    /// <param name="window">The window, or null for <c>OVER ()</c></param>
    public static WindowExpression RankOver(WindowSpec? window = null) => Over(SqlFunctionNames.RANK, [], window);
    /// <summary>
    /// DENSE_RANK() OVER (window): the rank of the row within its partition, without gaps after ties (1, 1, 2)
    /// </summary>
    /// <param name="window">The window, or null for <c>OVER ()</c></param>
    public static WindowExpression DenseRankOver(WindowSpec? window = null) => Over(SqlFunctionNames.DENSE_RANK, [], window);
    /// <summary>
    /// PERCENT_RANK() OVER (window): the relative rank of the row, from 0 to 1
    /// </summary>
    /// <param name="window">The window, or null for <c>OVER ()</c></param>
    public static WindowExpression PercentRankOver(WindowSpec? window = null) => Over(SqlFunctionNames.PERCENT_RANK, [], window);
    /// <summary>
    /// CUME_DIST() OVER (window): the fraction of rows preceding or tied with the row, from 0 to 1
    /// </summary>
    /// <param name="window">The window, or null for <c>OVER ()</c></param>
    public static WindowExpression CumeDistOver(WindowSpec? window = null) => Over(SqlFunctionNames.CUME_DIST, [], window);
    /// <summary>
    /// NTILE(buckets) OVER (window): the number of the bucket of the row, dividing the partition into buckets of equal size
    /// </summary>
    /// <param name="buckets">The number of buckets, positive</param>
    /// <param name="window">The window, or null for <c>OVER ()</c></param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the number of buckets is not positive</exception>
    public static WindowExpression NtileOver(int buckets, WindowSpec? window = null) => buckets > 0 ? Over(SqlFunctionNames.NTILE, [Int(buckets)], window) : throw new ArgumentOutOfRangeException(nameof(buckets), buckets, "The number of buckets must be positive");

    /// <summary>
    /// LAG(column, offset[, default]) OVER (window): the value of a previous row of the partition
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="window">The window, usually with ORDER BY</param>
    /// <param name="offset">How many rows before the current one</param>
    /// <param name="defaultValue">The value when that row does not exist (NULL if not set): an expression or mapped column is written as-is, anything else as a parameter</param>
    public static WindowExpression LagOver(string columnName, WindowSpec window, int offset = 1, object? defaultValue = null) => LagOver(Col(columnName), window, offset, defaultValue);
    /// <summary>
    /// LAG(expression, offset[, default]) OVER (window): the value of a previous row of the partition
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="window">The window, usually with ORDER BY</param>
    /// <param name="offset">How many rows before the current one</param>
    /// <param name="defaultValue">The value when that row does not exist (NULL if not set): an expression or mapped column is written as-is, anything else as a parameter</param>
    public static WindowExpression LagOver(ISqlExpression argument, WindowSpec window, int offset = 1, object? defaultValue = null) => Over(SqlFunctionNames.LAG, OffsetArguments(argument, offset, defaultValue), window);

    /// <summary>
    /// Reads a preceding mapped column value without a default value
    /// </summary>
    /// <typeparam name="T">The .NET type of the column values</typeparam>
    /// <param name="column">The mapped column</param>
    /// <param name="window">The window specification</param>
    /// <param name="offset">The nonnegative row offset</param>
    public static WindowExpression LagOver<T>(ColumnMap<T> column, WindowSpec window, int offset = 1) => LagOver((ISqlExpression)column, window, offset);

    /// <summary>
    /// Reads a preceding column value with a default converted by the mapped column
    /// </summary>
    /// <typeparam name="T">The .NET type of the column values</typeparam>
    /// <param name="column">The mapped column</param>
    /// <param name="window">The window specification</param>
    /// <param name="offset">The nonnegative row offset</param>
    /// <param name="defaultValue">The default value converted as the column stores it</param>
    public static WindowExpression LagOver<T>(ColumnMap<T> column, WindowSpec window, int offset, T defaultValue) => LagOver((ISqlExpression)column, window, offset, column.GetDbValue(defaultValue));

    /// <summary>
    /// Reads a preceding column value at offset one with a default converted by the mapped column
    /// </summary>
    /// <typeparam name="T">The .NET type of the column values</typeparam>
    /// <param name="column">The mapped column</param>
    /// <param name="window">The window specification</param>
    /// <param name="defaultValue">The default value converted as the column stores it</param>
    public static WindowExpression LagOver<T>(ColumnMap<T> column, WindowSpec window, T defaultValue) => LagOver(column, window, 1, defaultValue);

    /// <summary>
    /// LEAD(column, offset[, default]) OVER (window): the value of a following row of the partition
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="window">The window, usually with ORDER BY</param>
    /// <param name="offset">How many rows after the current one</param>
    /// <param name="defaultValue">The value when that row does not exist (NULL if not set): an expression or mapped column is written as-is, anything else as a parameter</param>
    public static WindowExpression LeadOver(string columnName, WindowSpec window, int offset = 1, object? defaultValue = null) => LeadOver(Col(columnName), window, offset, defaultValue);
    /// <summary>
    /// LEAD(expression, offset[, default]) OVER (window): the value of a following row of the partition
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="window">The window, usually with ORDER BY</param>
    /// <param name="offset">How many rows after the current one</param>
    /// <param name="defaultValue">The value when that row does not exist (NULL if not set): an expression or mapped column is written as-is, anything else as a parameter</param>
    public static WindowExpression LeadOver(ISqlExpression argument, WindowSpec window, int offset = 1, object? defaultValue = null) => Over(SqlFunctionNames.LEAD, OffsetArguments(argument, offset, defaultValue), window);

    /// <summary>
    /// Reads a following mapped column value without a default value
    /// </summary>
    /// <typeparam name="T">The .NET type of the column values</typeparam>
    /// <param name="column">The mapped column</param>
    /// <param name="window">The window specification</param>
    /// <param name="offset">The nonnegative row offset</param>
    public static WindowExpression LeadOver<T>(ColumnMap<T> column, WindowSpec window, int offset = 1) => LeadOver((ISqlExpression)column, window, offset);

    /// <summary>
    /// Reads a following column value with a default converted by the mapped column
    /// </summary>
    /// <typeparam name="T">The .NET type of the column values</typeparam>
    /// <param name="column">The mapped column</param>
    /// <param name="window">The window specification</param>
    /// <param name="offset">The nonnegative row offset</param>
    /// <param name="defaultValue">The default value converted as the column stores it</param>
    public static WindowExpression LeadOver<T>(ColumnMap<T> column, WindowSpec window, int offset, T defaultValue) => LeadOver((ISqlExpression)column, window, offset, column.GetDbValue(defaultValue));

    /// <summary>
    /// Reads a following column value at offset one with a default converted by the mapped column
    /// </summary>
    /// <typeparam name="T">The .NET type of the column values</typeparam>
    /// <param name="column">The mapped column</param>
    /// <param name="window">The window specification</param>
    /// <param name="defaultValue">The default value converted as the column stores it</param>
    public static WindowExpression LeadOver<T>(ColumnMap<T> column, WindowSpec window, T defaultValue) => LeadOver(column, window, 1, defaultValue);

    /// <summary>
    /// FIRST_VALUE(column) OVER (window): the value of the first row of the frame
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="window">The window</param>
    public static WindowExpression FirstValueOver(string columnName, WindowSpec window) => FirstValueOver(Col(columnName), window);
    /// <summary>
    /// FIRST_VALUE(expression) OVER (window): the value of the first row of the frame
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="window">The window</param>
    public static WindowExpression FirstValueOver(ISqlExpression argument, WindowSpec window) => Over(SqlFunctionNames.FIRST_VALUE, [argument], window);

    /// <summary>
    /// Reads the first mapped column value in the window frame
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="window">The window specification</param>
    public static WindowExpression FirstValueOver(IColumnMap column, WindowSpec window) => FirstValueOver((ISqlExpression)column, window);

    /// <summary>
    /// LAST_VALUE(column) OVER (window): the value of the last row of the frame.
    /// With ORDER BY, the default frame ends at the current row: add
    /// <c>.Rows(WindowFrameBound.UnboundedPreceding, WindowFrameBound.UnboundedFollowing)</c> to the window to get the last row of the partition.
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="window">The window</param>
    public static WindowExpression LastValueOver(string columnName, WindowSpec window) => LastValueOver(Col(columnName), window);
    /// <summary>
    /// LAST_VALUE(expression) OVER (window): the value of the last row of the frame.
    /// With ORDER BY, the default frame ends at the current row: add
    /// <c>.Rows(WindowFrameBound.UnboundedPreceding, WindowFrameBound.UnboundedFollowing)</c> to the window to get the last row of the partition.
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="window">The window</param>
    public static WindowExpression LastValueOver(ISqlExpression argument, WindowSpec window) => Over(SqlFunctionNames.LAST_VALUE, [argument], window);

    /// <summary>
    /// Reads the last mapped column value in the window frame
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="window">The window specification</param>
    public static WindowExpression LastValueOver(IColumnMap column, WindowSpec window) => LastValueOver((ISqlExpression)column, window);

    /// <summary>
    /// NTH_VALUE(column, n) OVER (window): the value of the n-th row of the frame
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="n">The position of the row in the frame, starting from 1</param>
    /// <param name="window">The window</param>
    public static WindowExpression NthValueOver(string columnName, int n, WindowSpec window) => NthValueOver(Col(columnName), n, window);
    /// <summary>
    /// NTH_VALUE(expression, n) OVER (window): the value of the n-th row of the frame
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="n">The position of the row in the frame, starting from 1</param>
    /// <param name="window">The window</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the position is not positive</exception>
    public static WindowExpression NthValueOver(ISqlExpression argument, int n, WindowSpec window) => n > 0 ? Over(SqlFunctionNames.NTH_VALUE, [argument, Int(n)], window) : throw new ArgumentOutOfRangeException(nameof(n), n, "The position must be positive");

    /// <summary>
    /// Reads the mapped column value at a position in the window frame
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="n">The one-based position</param>
    /// <param name="window">The window specification</param>
    public static WindowExpression NthValueOver(IColumnMap column, int n, WindowSpec window) => NthValueOver((ISqlExpression)column, n, window);

    /// <summary>
    /// A window-only function without a dedicated method and without arguments: <c>NAME() OVER (window)</c>
    /// </summary>
    /// <param name="functionName">The function name</param>
    /// <param name="window">The window</param>
    public static WindowExpression WindowFunction(string functionName, WindowSpec window) => Over(functionName, [], window);
    /// <summary>
    /// A window-only function without a dedicated method, on columns: <c>NAME(col1, ...) OVER (window)</c>
    /// </summary>
    /// <param name="functionName">The function name</param>
    /// <param name="window">The window</param>
    /// <param name="columnNames">The column names, optionally qualified</param>
    public static WindowExpression WindowFunction(string functionName, WindowSpec window, params string[] columnNames) => Over(functionName, [.. columnNames.Select(Col)], window);
    /// <summary>
    /// A window-only function without a dedicated method, with any arguments: <c>NAME(arg1, ...) OVER (window)</c>
    /// </summary>
    /// <param name="functionName">The function name</param>
    /// <param name="window">The window</param>
    /// <param name="arguments">The arguments: mapped columns or expressions</param>
    public static WindowExpression WindowFunction(string functionName, WindowSpec window, params ISqlExpression[] arguments) => Over(functionName, arguments, window);

    /// <summary>
    /// Creates a custom window function call on mapped columns
    /// </summary>
    /// <param name="functionName">The SQL function name</param>
    /// <param name="window">The window specification</param>
    /// <param name="columns">The mapped columns, in argument order</param>
    public static WindowExpression WindowFunction(string functionName, WindowSpec window, params IColumnMap[] columns) => WindowFunction(functionName, window, (ISqlExpression[])columns);

    #endregion

    #region Arithmetic

    //negli operandi aritmetici tratto una stringa come colonna, un numero come parametro e un'espressione così com'è

    /// <summary>
    /// Addition of two columns: <c>left + right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="rightColumn">The right column name, optionally qualified</param>
    public static ArithmeticExpression Add(string leftColumn, string rightColumn) => new(Col(leftColumn), ArithmeticOperator.Add, Col(rightColumn));
    /// <summary>
    /// Addition of a column and an expression: <c>left + right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The right operand: a column or an expression, written as-is</param>
    public static ArithmeticExpression Add(string leftColumn, ISqlExpression right) => new(Col(leftColumn), ArithmeticOperator.Add, right);
    /// <summary>
    /// Addition of a column and a number, written as a parameter: <c>left + right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The number</param>
    public static ArithmeticExpression Add<T>(string leftColumn, T right) where T : INumber<T> => new(Col(leftColumn), ArithmeticOperator.Add, new ValueExpression(right));
    /// <summary>
    /// Addition of a column and a nullable number, written as a parameter: <c>left + right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The number, or null</param>
    public static ArithmeticExpression Add<T>(string leftColumn, T? right) where T : struct, INumber<T> => new(Col(leftColumn), ArithmeticOperator.Add, new ValueExpression(right));
    /// <summary>
    /// Addition of an expression and another expression: <c>left + right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The right operand: a column or an expression, written as-is</param>
    public static ArithmeticExpression Add(IUntypedExpression left, ISqlExpression right) => new(left, ArithmeticOperator.Add, right);
    /// <summary>
    /// Addition of an expression and a number, written as a parameter: <c>left + right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The number</param>
    public static ArithmeticExpression Add<T>(IUntypedExpression left, T right) where T : INumber<T> => new(left, ArithmeticOperator.Add, new ValueExpression(right));
    /// <summary>
    /// Addition of an expression and a nullable number, written as a parameter: <c>left + right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The number, or null</param>
    public static ArithmeticExpression Add<T>(IUntypedExpression left, T? right) where T : struct, INumber<T> => new(left, ArithmeticOperator.Add, new ValueExpression(right));
    /// <summary>
    /// Addition of an expression and a column: <c>left + right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="rightColumn">The right column name, optionally qualified</param>
    public static ArithmeticExpression Add(IUntypedExpression left, string rightColumn) => new(left, ArithmeticOperator.Add, Col(rightColumn));

    /// <summary>
    /// Subtraction of two columns: <c>left - right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="rightColumn">The right column name, optionally qualified</param>
    public static ArithmeticExpression Subtract(string leftColumn, string rightColumn) => new(Col(leftColumn), ArithmeticOperator.Subtract, Col(rightColumn));
    /// <summary>
    /// Subtraction of a column and an expression: <c>left - right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The right operand: a column or an expression, written as-is</param>
    public static ArithmeticExpression Subtract(string leftColumn, ISqlExpression right) => new(Col(leftColumn), ArithmeticOperator.Subtract, right);
    /// <summary>
    /// Subtraction of a column and a number, written as a parameter: <c>left - right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The number</param>
    public static ArithmeticExpression Subtract<T>(string leftColumn, T right) where T : INumber<T> => new(Col(leftColumn), ArithmeticOperator.Subtract, new ValueExpression(right));
    /// <summary>
    /// Subtraction of a column and a nullable number, written as a parameter: <c>left - right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The number, or null</param>
    public static ArithmeticExpression Subtract<T>(string leftColumn, T? right) where T : struct, INumber<T> => new(Col(leftColumn), ArithmeticOperator.Subtract, new ValueExpression(right));
    /// <summary>
    /// Subtraction of an expression and another expression: <c>left - right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The right operand: a column or an expression, written as-is</param>
    public static ArithmeticExpression Subtract(IUntypedExpression left, ISqlExpression right) => new(left, ArithmeticOperator.Subtract, right);
    /// <summary>
    /// Subtraction of an expression and a number, written as a parameter: <c>left - right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The number</param>
    public static ArithmeticExpression Subtract<T>(IUntypedExpression left, T right) where T : INumber<T> => new(left, ArithmeticOperator.Subtract, new ValueExpression(right));
    /// <summary>
    /// Subtraction of an expression and a nullable number, written as a parameter: <c>left - right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The number, or null</param>
    public static ArithmeticExpression Subtract<T>(IUntypedExpression left, T? right) where T : struct, INumber<T> => new(left, ArithmeticOperator.Subtract, new ValueExpression(right));
    /// <summary>
    /// Subtraction of an expression and a column: <c>left - right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="rightColumn">The right column name, optionally qualified</param>
    public static ArithmeticExpression Subtract(IUntypedExpression left, string rightColumn) => new(left, ArithmeticOperator.Subtract, Col(rightColumn));

    /// <summary>
    /// Multiplication of two columns: <c>left * right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="rightColumn">The right column name, optionally qualified</param>
    public static ArithmeticExpression Multiply(string leftColumn, string rightColumn) => new(Col(leftColumn), ArithmeticOperator.Multiply, Col(rightColumn));
    /// <summary>
    /// Multiplication of a column and an expression: <c>left * right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The right operand: a column or an expression, written as-is</param>
    public static ArithmeticExpression Multiply(string leftColumn, ISqlExpression right) => new(Col(leftColumn), ArithmeticOperator.Multiply, right);
    /// <summary>
    /// Multiplication of a column and a number, written as a parameter: <c>left * right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The number</param>
    public static ArithmeticExpression Multiply<T>(string leftColumn, T right) where T : INumber<T> => new(Col(leftColumn), ArithmeticOperator.Multiply, new ValueExpression(right));
    /// <summary>
    /// Multiplication of a column and a nullable number, written as a parameter: <c>left * right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The number, or null</param>
    public static ArithmeticExpression Multiply<T>(string leftColumn, T? right) where T : struct, INumber<T> => new(Col(leftColumn), ArithmeticOperator.Multiply, new ValueExpression(right));
    /// <summary>
    /// Multiplication of an expression and another expression: <c>left * right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The right operand: a column or an expression, written as-is</param>
    public static ArithmeticExpression Multiply(IUntypedExpression left, ISqlExpression right) => new(left, ArithmeticOperator.Multiply, right);
    /// <summary>
    /// Multiplication of an expression and a number, written as a parameter: <c>left * right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The number</param>
    public static ArithmeticExpression Multiply<T>(IUntypedExpression left, T right) where T : INumber<T> => new(left, ArithmeticOperator.Multiply, new ValueExpression(right));
    /// <summary>
    /// Multiplication of an expression and a nullable number, written as a parameter: <c>left * right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The number, or null</param>
    public static ArithmeticExpression Multiply<T>(IUntypedExpression left, T? right) where T : struct, INumber<T> => new(left, ArithmeticOperator.Multiply, new ValueExpression(right));
    /// <summary>
    /// Multiplication of an expression and a column: <c>left * right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="rightColumn">The right column name, optionally qualified</param>
    public static ArithmeticExpression Multiply(IUntypedExpression left, string rightColumn) => new(left, ArithmeticOperator.Multiply, Col(rightColumn));

    /// <summary>
    /// Division of two columns: <c>left / right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="rightColumn">The right column name, optionally qualified</param>
    public static ArithmeticExpression Divide(string leftColumn, string rightColumn) => new(Col(leftColumn), ArithmeticOperator.Divide, Col(rightColumn));
    /// <summary>
    /// Division of a column and an expression: <c>left / right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The right operand: a column or an expression, written as-is</param>
    public static ArithmeticExpression Divide(string leftColumn, ISqlExpression right) => new(Col(leftColumn), ArithmeticOperator.Divide, right);
    /// <summary>
    /// Division of a column and a number, written as a parameter: <c>left / right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The number</param>
    public static ArithmeticExpression Divide<T>(string leftColumn, T right) where T : INumber<T> => new(Col(leftColumn), ArithmeticOperator.Divide, new ValueExpression(right));
    /// <summary>
    /// Division of a column and a nullable number, written as a parameter: <c>left / right</c>
    /// </summary>
    /// <param name="leftColumn">The left column name, optionally qualified</param>
    /// <param name="right">The number, or null</param>
    public static ArithmeticExpression Divide<T>(string leftColumn, T? right) where T : struct, INumber<T> => new(Col(leftColumn), ArithmeticOperator.Divide, new ValueExpression(right));
    /// <summary>
    /// Division of an expression and another expression: <c>left / right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The right operand: a column or an expression, written as-is</param>
    public static ArithmeticExpression Divide(IUntypedExpression left, ISqlExpression right) => new(left, ArithmeticOperator.Divide, right);
    /// <summary>
    /// Division of an expression and a number, written as a parameter: <c>left / right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The number</param>
    public static ArithmeticExpression Divide<T>(IUntypedExpression left, T right) where T : INumber<T> => new(left, ArithmeticOperator.Divide, new ValueExpression(right));
    /// <summary>
    /// Division of an expression and a nullable number, written as a parameter: <c>left / right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="right">The number, or null</param>
    public static ArithmeticExpression Divide<T>(IUntypedExpression left, T? right) where T : struct, INumber<T> => new(left, ArithmeticOperator.Divide, new ValueExpression(right));
    /// <summary>
    /// Division of an expression and a column: <c>left / right</c>
    /// </summary>
    /// <param name="left">The left operand: a mapped column or an expression</param>
    /// <param name="rightColumn">The right column name, optionally qualified</param>
    public static ArithmeticExpression Divide(IUntypedExpression left, string rightColumn) => new(left, ArithmeticOperator.Divide, Col(rightColumn));

    /// <summary>
    /// MOD(column, divisor): the remainder of the division
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="divisor">The divisor: a string is a column name, an expression or mapped column is written as-is, anything else is a parameter</param>
    public static FunctionExpression Mod(string columnName, object? divisor) => Mod(Col(columnName), divisor);
    /// <summary>
    /// MOD(expression, divisor): the remainder of the division
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="divisor">The divisor: a string is a column name, an expression or mapped column is written as-is, anything else is a parameter</param>
    public static FunctionExpression Mod(ISqlExpression argument, object? divisor) => new(SqlFunctionNames.MOD, [argument, divisor is string column ? Col(column) : Arg(divisor)]);

    /// <summary>
    /// Creates the add of a numeric column and a value of its type, so a value of another type is a compile error
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The value, written as a parameter</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T> Add<T>(ITypedExpression<T> left, T right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Add, Arg(left.GetDbValue(right))).As<T>();

    /// <summary>
    /// Creates the add of two numeric columns or expressions of the same type
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the columns</typeparam>
    /// <param name="left">The typed column or expression on the left</param>
    /// <param name="right">The typed column or expression on the right</param>
    /// <returns>The typed expression, accepted where a value of the type of the columns is</returns>
    public static TypedExpression<T> Add<T>(ITypedExpression<T> left, ITypedExpression<T> right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Add, right).As<T>();

    /// <summary>
    /// Creates the add of a numeric column and an expression without a type, written as it is
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The expression without a type (e.g. an aggregate)</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T> Add<T>(ITypedExpression<T> left, IUntypedExpression right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Add, right).As<T>();

    /// <summary>
    /// Creates the add of a numeric column that accepts NULL and a value of its type
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column, without nullability</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The value, written as a parameter</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T?> Add<T>(ITypedExpression<T?> left, T right) where T : struct, INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Add, Arg(left.GetDbValue(right))).As<T?>();

    /// <summary>
    /// Creates the add of two numeric columns or expressions that accept NULL
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the columns, without nullability</typeparam>
    /// <param name="left">The typed column or expression on the left</param>
    /// <param name="right">The typed column or expression on the right</param>
    /// <returns>The typed expression, accepted where a value of the type of the columns is</returns>
    public static TypedExpression<T?> Add<T>(ITypedExpression<T?> left, ITypedExpression<T?> right) where T : struct, INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Add, right).As<T?>();

    /// <summary>
    /// Creates the subtract of a numeric column and a value of its type, so a value of another type is a compile error
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The value, written as a parameter</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T> Subtract<T>(ITypedExpression<T> left, T right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Subtract, Arg(left.GetDbValue(right))).As<T>();

    /// <summary>
    /// Creates the subtract of two numeric columns or expressions of the same type
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the columns</typeparam>
    /// <param name="left">The typed column or expression on the left</param>
    /// <param name="right">The typed column or expression on the right</param>
    /// <returns>The typed expression, accepted where a value of the type of the columns is</returns>
    public static TypedExpression<T> Subtract<T>(ITypedExpression<T> left, ITypedExpression<T> right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Subtract, right).As<T>();

    /// <summary>
    /// Creates the subtract of a numeric column and an expression without a type, written as it is
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The expression without a type (e.g. an aggregate)</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T> Subtract<T>(ITypedExpression<T> left, IUntypedExpression right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Subtract, right).As<T>();

    /// <summary>
    /// Creates the subtract of a numeric column that accepts NULL and a value of its type
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column, without nullability</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The value, written as a parameter</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T?> Subtract<T>(ITypedExpression<T?> left, T right) where T : struct, INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Subtract, Arg(left.GetDbValue(right))).As<T?>();

    /// <summary>
    /// Creates the subtract of two numeric columns or expressions that accept NULL
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the columns, without nullability</typeparam>
    /// <param name="left">The typed column or expression on the left</param>
    /// <param name="right">The typed column or expression on the right</param>
    /// <returns>The typed expression, accepted where a value of the type of the columns is</returns>
    public static TypedExpression<T?> Subtract<T>(ITypedExpression<T?> left, ITypedExpression<T?> right) where T : struct, INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Subtract, right).As<T?>();

    /// <summary>
    /// Creates the multiply of a numeric column and a value of its type, so a value of another type is a compile error
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The value, written as a parameter</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T> Multiply<T>(ITypedExpression<T> left, T right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Multiply, Arg(left.GetDbValue(right))).As<T>();

    /// <summary>
    /// Creates the multiply of two numeric columns or expressions of the same type
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the columns</typeparam>
    /// <param name="left">The typed column or expression on the left</param>
    /// <param name="right">The typed column or expression on the right</param>
    /// <returns>The typed expression, accepted where a value of the type of the columns is</returns>
    public static TypedExpression<T> Multiply<T>(ITypedExpression<T> left, ITypedExpression<T> right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Multiply, right).As<T>();

    /// <summary>
    /// Creates the multiply of a numeric column and an expression without a type, written as it is
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The expression without a type (e.g. an aggregate)</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T> Multiply<T>(ITypedExpression<T> left, IUntypedExpression right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Multiply, right).As<T>();

    /// <summary>
    /// Creates the multiply of a numeric column that accepts NULL and a value of its type
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column, without nullability</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The value, written as a parameter</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T?> Multiply<T>(ITypedExpression<T?> left, T right) where T : struct, INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Multiply, Arg(left.GetDbValue(right))).As<T?>();

    /// <summary>
    /// Creates the multiply of two numeric columns or expressions that accept NULL
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the columns, without nullability</typeparam>
    /// <param name="left">The typed column or expression on the left</param>
    /// <param name="right">The typed column or expression on the right</param>
    /// <returns>The typed expression, accepted where a value of the type of the columns is</returns>
    public static TypedExpression<T?> Multiply<T>(ITypedExpression<T?> left, ITypedExpression<T?> right) where T : struct, INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Multiply, right).As<T?>();

    /// <summary>
    /// Creates the divide of a numeric column and a value of its type, so a value of another type is a compile error
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The value, written as a parameter</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T> Divide<T>(ITypedExpression<T> left, T right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Divide, Arg(left.GetDbValue(right))).As<T>();

    /// <summary>
    /// Creates the divide of two numeric columns or expressions of the same type
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the columns</typeparam>
    /// <param name="left">The typed column or expression on the left</param>
    /// <param name="right">The typed column or expression on the right</param>
    /// <returns>The typed expression, accepted where a value of the type of the columns is</returns>
    public static TypedExpression<T> Divide<T>(ITypedExpression<T> left, ITypedExpression<T> right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Divide, right).As<T>();

    /// <summary>
    /// Creates the divide of a numeric column and an expression without a type, written as it is
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The expression without a type (e.g. an aggregate)</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T> Divide<T>(ITypedExpression<T> left, IUntypedExpression right) where T : INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Divide, right).As<T>();

    /// <summary>
    /// Creates the divide of a numeric column that accepts NULL and a value of its type
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the column, without nullability</typeparam>
    /// <param name="left">The typed column or expression</param>
    /// <param name="right">The value, written as a parameter</param>
    /// <returns>The typed expression, accepted where a value of the type of the column is</returns>
    public static TypedExpression<T?> Divide<T>(ITypedExpression<T?> left, T right) where T : struct, INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Divide, Arg(left.GetDbValue(right))).As<T?>();

    /// <summary>
    /// Creates the divide of two numeric columns or expressions that accept NULL
    /// </summary>
    /// <typeparam name="T">The numeric .NET type of the columns, without nullability</typeparam>
    /// <param name="left">The typed column or expression on the left</param>
    /// <param name="right">The typed column or expression on the right</param>
    /// <returns>The typed expression, accepted where a value of the type of the columns is</returns>
    public static TypedExpression<T?> Divide<T>(ITypedExpression<T?> left, ITypedExpression<T?> right) where T : struct, INumber<T> => new ArithmeticExpression(left, ArithmeticOperator.Divide, right).As<T?>();

    #endregion

    #region CASE and IF

    /// <summary>
    /// A searched CASE: <c>CASE WHEN condition THEN result ... [ELSE result] END</c>; add the branches with <c>.When(...)</c>
    /// (e.g. <c>Case().When(w => w.AddComparison("o.total", 100, Operator.GreaterThan), "big").Else("small")</c>)
    /// </summary>
    public static CaseExpression Case() => CaseExpression.Empty;
    /// <summary>
    /// A simple CASE on a column: <c>CASE column WHEN value THEN result ... [ELSE result] END</c>
    /// (e.g. <c>Case("o.status").When("paid", "Pagato").Else("Altro")</c>)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static SimpleCaseExpression Case(string columnName) => new(Col(columnName));
    /// <summary>
    /// A simple CASE on an expression: <c>CASE expression WHEN value THEN result ... [ELSE result] END</c>
    /// </summary>
    /// <param name="operand">A mapped column or an expression</param>
    public static SimpleCaseExpression Case(ISqlExpression operand) => new(operand);
    /// <summary>
    /// A simple CASE on a typed column or expression, whose branches take values of its type, written as the database stores them
    /// (e.g. <c>Case(u.Status).When(UserEnums.Status.Active, "Attivo").Else("Altro")</c>)
    /// </summary>
    /// <typeparam name="T">The .NET type of the operand</typeparam>
    /// <param name="operand">The typed column or expression</param>
    public static SimpleCaseExpression<T> Case<T>(ITypedExpression<T> operand) => new(operand);
    /// <summary>
    /// A condition with two results, written as <c>CASE WHEN condition THEN whenTrue ELSE whenFalse END</c>, the same on every database
    /// (e.g. <c>If(o.Total.GreaterThan(100), "big", "small")</c>)
    /// </summary>
    /// <param name="condition">The condition</param>
    /// <param name="whenTrue">The result when the condition is true: an expression or mapped column is written as-is, anything else as a parameter</param>
    /// <param name="whenFalse">The result when the condition is false or unknown (NULL): an expression or mapped column is written as-is, anything else as a parameter</param>
    public static CaseExpression If(PredicateCollection condition, object? whenTrue, object? whenFalse) => CaseExpression.Empty.When(condition, whenTrue).Else(whenFalse);
    /// <summary>
    /// A condition with two results, building the condition with a predicate collection: <c>CASE WHEN condition THEN whenTrue ELSE whenFalse END</c>
    /// (e.g. <c>If(w => w.AddComparison("o.total", 100, Operator.GreaterThan), "big", "small")</c>)
    /// </summary>
    /// <param name="condition">Builds the condition on an empty predicate collection</param>
    /// <param name="whenTrue">The result when the condition is true: an expression or mapped column is written as-is, anything else as a parameter</param>
    /// <param name="whenFalse">The result when the condition is false or unknown (NULL): an expression or mapped column is written as-is, anything else as a parameter</param>
    public static CaseExpression If(Func<PredicateCollection, PredicateCollection> condition, object? whenTrue, object? whenFalse) => CaseExpression.Empty.When(condition, whenTrue).Else(whenFalse);

    #endregion

    #region Conversion

    /// <summary>
    /// CAST(column AS type)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="typeName">The target type, as the database names it (e.g. "DECIMAL(10, 2)", "CHAR(20)")</param>
    public static CastExpression Cast(string columnName, string typeName) => new CastExpression(Col(columnName), typeName);
    /// <summary>
    /// CAST(expression AS type)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="typeName">The target type, as the database names it (e.g. "DECIMAL(10, 2)", "CHAR(20)")</param>
    public static CastExpression Cast(ISqlExpression argument, string typeName) => new CastExpression(argument, typeName);

    /// <summary>
    /// Creates a CAST call on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="typeName">The SQL type to cast to</param>
    public static CastExpression Cast(IColumnMap column, string typeName) => Cast((ISqlExpression)column, typeName);

    /// <summary>
    /// CAST(column AS type) to a portable type, written with the name of the database (e.g. <see cref="SqlDataType.Text"/> is <c>CHAR</c> in MySQL and <c>text</c> in PostgreSQL)
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="type">The portable target type</param>
    public static PortableCastExpression Cast(string columnName, SqlDataType type) => new PortableCastExpression(Col(columnName), type);
    /// <summary>
    /// CAST(expression AS type) to a portable type, written with the name of the database (e.g. <see cref="SqlDataType.Text"/> is <c>CHAR</c> in MySQL and <c>text</c> in PostgreSQL)
    /// </summary>
    /// <param name="argument">A mapped column or an expression</param>
    /// <param name="type">The portable target type</param>
    public static PortableCastExpression Cast(ISqlExpression argument, SqlDataType type) => new PortableCastExpression(argument, type);
    /// <summary>
    /// Creates a CAST call to a portable type on a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="type">The portable target type</param>
    public static PortableCastExpression Cast(IColumnMap column, SqlDataType type) => Cast((ISqlExpression)column, type);

    #endregion

    #region Generic functions

    /// <summary>
    /// A function call without arguments (e.g. <c>Func("NOW")</c>)
    /// </summary>
    /// <param name="functionName">The function name</param>
    public static FunctionExpression Func(string functionName) => new FunctionExpression(functionName, []);
    /// <summary>
    /// A function call on columns (e.g. <c>Func("YEAR", "o.created_at")</c>, <c>Func("GREATEST", "a", "b")</c>)
    /// </summary>
    /// <param name="functionName">The function name</param>
    /// <param name="columnNames">The column names, optionally qualified</param>
    public static FunctionExpression Func(string functionName, params string[] columnNames) => new FunctionExpression(functionName, [.. columnNames.Select(Col)]);
    /// <summary>
    /// A function call with any arguments: mapped columns, <see cref="Column(string)"/>, <see cref="Value"/>, <see cref="Raw"/> or other expressions
    /// (e.g. <c>Func("IFNULL", Column("nickname"), Value("anonymous"))</c>)
    /// </summary>
    /// <param name="functionName">The function name</param>
    /// <param name="arguments">The arguments</param>
    public static FunctionExpression Func(string functionName, params ISqlExpression[] arguments) => new FunctionExpression(functionName, arguments);

    /// <summary>
    /// Creates a custom scalar function call on mapped columns
    /// </summary>
    /// <param name="functionName">The SQL function name</param>
    /// <param name="columns">The mapped columns, in argument order</param>
    public static FunctionExpression Func(string functionName, params IColumnMap[] columns) => Func(functionName, (ISqlExpression[])columns);

    /// <summary>
    /// An aggregate function without arguments and without a dedicated method, usable alone or with
    /// <see cref="AggregateFunctionExpression.Over()"/>
    /// </summary>
    /// <param name="functionName">The function name</param>
    public static AggregateFunctionExpression Aggregate(string functionName) => new(functionName, []);
    /// <summary>
    /// An aggregate function without a dedicated method, usable alone or with
    /// <see cref="AggregateFunctionExpression.Over()"/> (e.g. <c>Aggregate("STDDEV_SAMP", "o.total").Over(PartitionBy("o.user_id"))</c>)
    /// </summary>
    /// <param name="functionName">The function name</param>
    /// <param name="columnNames">The column names, optionally qualified</param>
    public static AggregateFunctionExpression Aggregate(string functionName, params string[] columnNames) => new(functionName, [.. columnNames.Select(Col)]);
    /// <summary>
    /// An aggregate function without a dedicated method, with any arguments, usable alone or with
    /// <see cref="AggregateFunctionExpression.Over()"/>
    /// </summary>
    /// <param name="functionName">The function name</param>
    /// <param name="arguments">The arguments: mapped columns or expressions</param>
    public static AggregateFunctionExpression Aggregate(string functionName, params ISqlExpression[] arguments) => new(functionName, arguments);

    /// <summary>
    /// Creates a custom aggregate function call on mapped columns
    /// </summary>
    /// <param name="functionName">The SQL function name</param>
    /// <param name="columns">The mapped columns, in argument order</param>
    public static AggregateFunctionExpression Aggregate(string functionName, params IColumnMap[] columns) => Aggregate(functionName, (ISqlExpression[])columns);

    #endregion

    #region Operands

    /// <summary>
    /// A column, by name
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified</param>
    public static ColumnExpression Column(string columnName) => new ColumnExpression(columnName);
    /// <summary>
    /// A value, written as a parameter (a query is written as a subquery)
    /// </summary>
    /// <param name="value">The value</param>
    public static ValueExpression Value(object? value) => new ValueExpression(value);
    /// <summary>
    /// Raw SQL, written as-is (e.g. <c>Raw("INTERVAL 1 DAY")</c>)
    /// </summary>
    /// <param name="sql">The raw SQL</param>
    public static RawExpression Raw(string sql) => new RawExpression(sql);
    /// <summary>
    /// A select query used as a value, written in parentheses (e.g. <c>Func("COALESCE", Subquery(query), Value(0))</c>): the query must return one column, and at most one row where the database requires it
    /// </summary>
    /// <param name="query">The select query</param>
    /// <exception cref="ArgumentNullException">Thrown when the query is null</exception>
    public static SubqueryExpression Subquery(SelectQuery query) => new SubqueryExpression(query);

    #endregion

    /// <summary>
    /// An aggregate function call with a single argument
    /// </summary>
    private static AggregateFunctionExpression AggregateCall(string name, ISqlExpression argument, bool distinct = false) => new(name, [argument], distinct);

    /// <summary>
    /// A function call with a single argument
    /// </summary>
    private static FunctionExpression Function(string name, ISqlExpression argument, bool distinct = false) => new(name, [argument], distinct);

    /// <summary>
    /// A window-only function over a window (OVER () when the window is null)
    /// </summary>
    private static WindowExpression Over(string name, IReadOnlyList<ISqlExpression> arguments, WindowSpec? window) => new(new FunctionExpression(name, arguments), window ?? WindowSpec.Empty);

    /// <summary>
    /// LAG / LEAD arguments: the default value is written only when set
    /// </summary>
    private static IReadOnlyList<ISqlExpression> OffsetArguments(ISqlExpression argument, int offset, object? defaultValue)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset), offset, "The offset cannot be negative");
        return defaultValue == null ? [argument, Int(offset)] : [argument, Int(offset), Arg(defaultValue)];
    }

    /// <summary>
    /// A column by name
    /// </summary>
    private static ColumnExpression Col(string columnName) => new(columnName);

    /// <summary>
    /// A value argument: query stubs (other than queries) as-is, anything else as a parameter or subquery
    /// </summary>
    internal static ISqlExpression Arg(object? value) => value is ISqlExpression expression ? expression : new ValueExpression(value);

    /// <summary>
    /// Writes an integer as a safe literal instead of a parameter, e.g. for a long IN list, a CTE anchor or the same ROUND(x, 2) in SELECT and GROUP BY
    /// </summary>
    /// <param name="value">The integer; unsigned 32-bit values fit as well</param>
    public static RawExpression Int(long value) => new(value.ToString(CultureInfo.InvariantCulture));
}
