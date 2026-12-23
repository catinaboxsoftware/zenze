namespace Zenze.Queries.Expressions;

/// <summary>
/// Holds the canonical names of the functions created by <see cref="SqlExpression"/>.
/// A dialect can recognize these names in <see cref="Dialects.SqlDialectBase.AppendFunction"/> and write the function in its own syntax.
/// The set is open: extension libraries can define their own names.
/// </summary>
public static class SqlFunctionNames
{
    /// <summary>
    /// Holds the name of COUNT
    /// </summary>
    public const string COUNT = "COUNT";

    /// <summary>
    /// Holds the name of SUM
    /// </summary>
    public const string SUM = "SUM";

    /// <summary>
    /// Holds the name of AVG
    /// </summary>
    public const string AVG = "AVG";

    /// <summary>
    /// Holds the name of MIN
    /// </summary>
    public const string MIN = "MIN";

    /// <summary>
    /// Holds the name of MAX
    /// </summary>
    public const string MAX = "MAX";

    /// <summary>
    /// Holds the name of GROUPING: whether a column is rolled up in a super-aggregate row
    /// </summary>
    public const string GROUPING = "GROUPING";

    /// <summary>
    /// Holds the name of COALESCE
    /// </summary>
    public const string COALESCE = "COALESCE";

    /// <summary>
    /// Holds the name of NULLIF
    /// </summary>
    public const string NULLIF = "NULLIF";

    /// <summary>
    /// Holds the name of UPPER
    /// </summary>
    public const string UPPER = "UPPER";

    /// <summary>
    /// Holds the name of LOWER
    /// </summary>
    public const string LOWER = "LOWER";

    /// <summary>
    /// Holds the name of TRIM
    /// </summary>
    public const string TRIM = "TRIM";

    /// <summary>
    /// Holds the name of ABS
    /// </summary>
    public const string ABS = "ABS";

    /// <summary>
    /// Holds the name of ROUND
    /// </summary>
    public const string ROUND = "ROUND";

    /// <summary>
    /// Holds the name of MOD
    /// </summary>
    public const string MOD = "MOD";

    /// <summary>
    /// Holds the name of the string concatenation: <c>a || b</c> in standard SQL, <c>CONCAT(a, b)</c> in MySQL
    /// </summary>
    public const string CONCAT = "CONCAT";

    /// <summary>
    /// Holds the name of the length in characters: <c>CHAR_LENGTH(x)</c> in standard SQL and MySQL, <c>LEN(x)</c> in SQL Server
    /// </summary>
    public const string LENGTH = "LENGTH";

    /// <summary>
    /// Holds the name of the substring: <c>SUBSTRING(x FROM a FOR b)</c> in standard SQL, <c>SUBSTRING(x, a, b)</c> in MySQL
    /// </summary>
    public const string SUBSTRING = "SUBSTRING";

    /// <summary>
    /// Holds the name of the current date and time: <c>CURRENT_TIMESTAMP</c>, without parentheses
    /// </summary>
    public const string CURRENT_TIMESTAMP = "CURRENT_TIMESTAMP";

    /// <summary>
    /// Holds the name of the current date: <c>CURRENT_DATE</c>, without parentheses
    /// </summary>
    public const string CURRENT_DATE = "CURRENT_DATE";

    /// <summary>
    /// Holds the name of the year of a date or timestamp, as an integer: <c>YEAR(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(YEAR FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string YEAR = "YEAR";

    /// <summary>
    /// Holds the name of the month of a date or timestamp (1-12), as an integer: <c>MONTH(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(MONTH FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string MONTH = "MONTH";

    /// <summary>
    /// Holds the name of the day of the month of a date or timestamp (1-31), as an integer: <c>DAY(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(DAY FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string DAY = "DAY";

    /// <summary>
    /// Holds the name of the hour of a timestamp (0-23), as an integer: <c>HOUR(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(HOUR FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string HOUR = "HOUR";

    /// <summary>
    /// Holds the name of the minute of a timestamp (0-59), as an integer: <c>MINUTE(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(MINUTE FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string MINUTE = "MINUTE";

    /// <summary>
    /// Holds the name of the second of a timestamp (0-59, without fractions), as an integer: <c>SECOND(x)</c> in MySQL and MariaDB, <c>CAST(EXTRACT(SECOND FROM x) AS integer)</c> in PostgreSQL, <c>CAST(strftime(..., x) AS INTEGER)</c> in SQLite
    /// </summary>
    public const string SECOND = "SECOND";

    /// <summary>
    /// Holds the name of ROW_NUMBER (window function)
    /// </summary>
    public const string ROW_NUMBER = "ROW_NUMBER";

    /// <summary>
    /// Holds the name of RANK (window function)
    /// </summary>
    public const string RANK = "RANK";

    /// <summary>
    /// Holds the name of DENSE_RANK (window function)
    /// </summary>
    public const string DENSE_RANK = "DENSE_RANK";

    /// <summary>
    /// Holds the name of PERCENT_RANK (window function)
    /// </summary>
    public const string PERCENT_RANK = "PERCENT_RANK";

    /// <summary>
    /// Holds the name of CUME_DIST (window function)
    /// </summary>
    public const string CUME_DIST = "CUME_DIST";

    /// <summary>
    /// Holds the name of NTILE (window function)
    /// </summary>
    public const string NTILE = "NTILE";

    /// <summary>
    /// Holds the name of LAG (window function)
    /// </summary>
    public const string LAG = "LAG";

    /// <summary>
    /// Holds the name of LEAD (window function)
    /// </summary>
    public const string LEAD = "LEAD";

    /// <summary>
    /// Holds the name of FIRST_VALUE (window function)
    /// </summary>
    public const string FIRST_VALUE = "FIRST_VALUE";

    /// <summary>
    /// Holds the name of LAST_VALUE (window function)
    /// </summary>
    public const string LAST_VALUE = "LAST_VALUE";

    /// <summary>
    /// Holds the name of NTH_VALUE (window function)
    /// </summary>
    public const string NTH_VALUE = "NTH_VALUE";
}
