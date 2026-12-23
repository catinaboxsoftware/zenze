namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a type to convert to that every database supports, written by the dialect with its own name (see <see cref="SqlExpression.Cast(ISqlExpression, SqlDataType)"/>)
/// </summary>
public enum SqlDataType
{
    /// <summary>
    /// Represents text: <c>CHAR</c> in MySQL and MariaDB, <c>text</c> in PostgreSQL, <c>TEXT</c> in SQLite
    /// </summary>
    Text,

    /// <summary>
    /// Represents an integer: <c>SIGNED</c> in MySQL and MariaDB, <c>bigint</c> in PostgreSQL, <c>INTEGER</c> in SQLite
    /// </summary>
    Integer,

    /// <summary>
    /// Represents an exact decimal number: <c>DECIMAL(65, 30)</c> in MySQL and MariaDB, <c>numeric</c> in PostgreSQL, <c>NUMERIC</c> in SQLite
    /// </summary>
    Decimal,

    /// <summary>
    /// Represents a date: <c>DATE</c> in MySQL, MariaDB and PostgreSQL, <c>date(x)</c> in SQLite
    /// </summary>
    Date,

    /// <summary>
    /// Represents a date and time: <c>DATETIME</c> in MySQL and MariaDB, <c>timestamp</c> in PostgreSQL, <c>datetime(x)</c> in SQLite
    /// </summary>
    DateTime
}
