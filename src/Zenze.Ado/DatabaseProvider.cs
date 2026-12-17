namespace Zenze.Ado;

/// <summary>
/// Identifies the database a dialect writes SQL for, to branch at runtime on what only some databases have
/// </summary>
public enum DatabaseProvider
{
    /// <summary>
    /// A dialect of another package, or the standard one
    /// </summary>
    Other,

    /// <summary>
    /// MySQL
    /// </summary>
    MySql,

    /// <summary>
    /// MariaDB
    /// </summary>
    MariaDb,

    /// <summary>
    /// PostgreSQL
    /// </summary>
    PostgreSql,

    /// <summary>
    /// SQLite
    /// </summary>
    Sqlite,

    /// <summary>
    /// SQL Server
    /// </summary>
    SqlServer
}
