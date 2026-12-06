namespace Zenze.Queries.Expressions;

/// <summary>
/// A type to convert to that every database supports, written by the dialect with its own name (see <see cref="SqlExpression.Cast(ISqlExpression, SqlDataType)"/>)
/// </summary>
public enum SqlDataType
{
    /// <summary>
    /// Text: <c>CHAR</c> in MySQL and MariaDB, <c>text</c> in PostgreSQL, <c>TEXT</c> in SQLite
    /// </summary>
    Text,
    /// <summary>
    /// Integer: <c>SIGNED</c> in MySQL and MariaDB, <c>bigint</c> in PostgreSQL, <c>INTEGER</c> in SQLite
    /// </summary>
    Integer,
    /// <summary>
    /// Exact decimal number: <c>DECIMAL(65, 30)</c> in MySQL and MariaDB, <c>numeric</c> in PostgreSQL, <c>NUMERIC</c> in SQLite
    /// </summary>
    Decimal,
    /// <summary>
    /// Date: <c>DATE</c> in MySQL, MariaDB and PostgreSQL, <c>date(x)</c> in SQLite
    /// </summary>
    Date,
    /// <summary>
    /// Date and time: <c>DATETIME</c> in MySQL and MariaDB, <c>timestamp</c> in PostgreSQL, <c>datetime(x)</c> in SQLite
    /// </summary>
    DateTime
}
