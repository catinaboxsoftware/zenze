namespace Zenze.Ado;

/// <summary>
/// Identifies the database a dialect writes SQL for, to branch at runtime on what only some databases have
/// </summary>
public enum DatabaseProvider
{
    /// <summary>
    /// Represents a dialect of another package, or the standard one
    /// </summary>
    Other,

    /// <summary>
    /// Represents MySQL
    /// </summary>
    MySql,

    /// <summary>
    /// Represents MariaDB
    /// </summary>
    MariaDb,

    /// <summary>
    /// Represents PostgreSQL
    /// </summary>
    PostgreSql,

    /// <summary>
    /// Represents SQLite
    /// </summary>
    Sqlite,

    /// <summary>
    /// Represents SQL Server
    /// </summary>
    SqlServer
}
