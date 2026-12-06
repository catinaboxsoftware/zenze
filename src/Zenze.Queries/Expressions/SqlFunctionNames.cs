namespace Zenze.Queries.Expressions;

/// <summary>
/// Canonical names of the functions created by <see cref="SqlExpression"/>.
/// A dialect can recognize these names in <see cref="Dialects.SqlDialectBase.AppendFunction"/> and write the function in its own syntax.
/// The set is open: extension libraries can define their own names.
/// </summary>
public static class SqlFunctionNames
{
    /// <summary>
    /// COUNT
    /// </summary>
    public const string COUNT = "COUNT";
    /// <summary>
    /// SUM
    /// </summary>
    public const string SUM = "SUM";
    /// <summary>
    /// AVG
    /// </summary>
    public const string AVG = "AVG";
    /// <summary>
    /// MIN
    /// </summary>
    public const string MIN = "MIN";
    /// <summary>
    /// MAX
    /// </summary>
    public const string MAX = "MAX";
    /// <summary>
    /// GROUPING: whether a column is rolled up in a super-aggregate row
    /// </summary>
    public const string GROUPING = "GROUPING";
    /// <summary>
    /// COALESCE
    /// </summary>
    public const string COALESCE = "COALESCE";
    /// <summary>
    /// NULLIF
    /// </summary>
    public const string NULLIF = "NULLIF";
    /// <summary>
    /// UPPER
    /// </summary>
    public const string UPPER = "UPPER";
    /// <summary>
    /// LOWER
    /// </summary>
    public const string LOWER = "LOWER";
    /// <summary>
    /// TRIM
    /// </summary>
    public const string TRIM = "TRIM";
    /// <summary>
    /// ABS
    /// </summary>
    public const string ABS = "ABS";
    /// <summary>
    /// ROUND
    /// </summary>
    public const string ROUND = "ROUND";
    /// <summary>
    /// MOD
    /// </summary>
    public const string MOD = "MOD";
    /// <summary>
    /// String concatenation: <c>a || b</c> in standard SQL, <c>CONCAT(a, b)</c> in MySQL
    /// </summary>
    public const string CONCAT = "CONCAT";
    /// <summary>
    /// Length in characters: <c>CHAR_LENGTH(x)</c> in standard SQL and MySQL, <c>LEN(x)</c> in SQL Server
    /// </summary>
    public const string LENGTH = "LENGTH";
    /// <summary>
    /// Substring: <c>SUBSTRING(x FROM a FOR b)</c> in standard SQL, <c>SUBSTRING(x, a, b)</c> in MySQL
    /// </summary>
    public const string SUBSTRING = "SUBSTRING";
    /// <summary>
    /// Current date and time: <c>CURRENT_TIMESTAMP</c>, without parentheses
    /// </summary>
    public const string CURRENT_TIMESTAMP = "CURRENT_TIMESTAMP";
    /// <summary>
    /// Current date: <c>CURRENT_DATE</c>, without parentheses
    /// </summary>
    public const string CURRENT_DATE = "CURRENT_DATE";
    /// <summary>
    /// Year of a date or timestamp, as an integer: <c>YEAR(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(YEAR FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string YEAR = "YEAR";
    /// <summary>
    /// Month of a date or timestamp (1-12), as an integer: <c>MONTH(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(MONTH FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string MONTH = "MONTH";
    /// <summary>
    /// Day of the month of a date or timestamp (1-31), as an integer: <c>DAY(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(DAY FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string DAY = "DAY";
    /// <summary>
    /// Hour of a timestamp (0-23), as an integer: <c>HOUR(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(HOUR FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string HOUR = "HOUR";
    /// <summary>
    /// Minute of a timestamp (0-59), as an integer: <c>MINUTE(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(MINUTE FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string MINUTE = "MINUTE";
    /// <summary>
    /// Second of a timestamp (0-59, without fractions), as an integer: <c>SECOND(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(SECOND FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string SECOND = "SECOND";
    /// <summary>
    /// ROW_NUMBER (window function)
    /// </summary>
    public const string ROW_NUMBER = "ROW_NUMBER";
    /// <summary>
    /// RANK (window function)
    /// </summary>
    public const string RANK = "RANK";
    /// <summary>
    /// DENSE_RANK (window function)
    /// </summary>
    public const string DENSE_RANK = "DENSE_RANK";
    /// <summary>
    /// PERCENT_RANK (window function)
    /// </summary>
    public const string PERCENT_RANK = "PERCENT_RANK";
    /// <summary>
    /// CUME_DIST (window function)
    /// </summary>
    public const string CUME_DIST = "CUME_DIST";
    /// <summary>
    /// NTILE (window function)
    /// </summary>
    public const string NTILE = "NTILE";
    /// <summary>
    /// LAG (window function)
    /// </summary>
    public const string LAG = "LAG";
    /// <summary>
    /// LEAD (window function)
    /// </summary>
    public const string LEAD = "LEAD";
    /// <summary>
    /// FIRST_VALUE (window function)
    /// </summary>
    public const string FIRST_VALUE = "FIRST_VALUE";
    /// <summary>
    /// LAST_VALUE (window function)
    /// </summary>
    public const string LAST_VALUE = "LAST_VALUE";
    /// <summary>
    /// NTH_VALUE (window function)
    /// </summary>
    public const string NTH_VALUE = "NTH_VALUE";
}
