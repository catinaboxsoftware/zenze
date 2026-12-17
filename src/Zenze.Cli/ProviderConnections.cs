using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Providers.SqlServer;
using Zenze.Queries.Dialects;

namespace Zenze.Cli;

/// <summary>
/// Opens the data source and gives the dialect of the database of a provider of the command line
/// </summary>
public static class ProviderConnections
{
    /// <summary>
    /// Creates the data source of the driver of a provider and gives its dialect
    /// </summary>
    /// <param name="provider">The provider as the arguments give it: <c>mysql</c> (also what the scaffolding gives for MariaDB), <c>mariadb</c>, <c>postgresql</c>, <c>sqlite</c> or <c>sqlserver</c></param>
    /// <param name="connectionString">The connection string</param>
    /// <param name="isReadOnly">Whether a SQLite file is opened read-only, so that a wrong path is an error and not a new empty database</param>
    /// <returns>The data source, to dispose, and the dialect</returns>
    public static (DbDataSource DataSource, SqlDialectBase Dialect) Create(string provider, string connectionString, bool isReadOnly) => provider switch
    {
        "mariadb" => (new MySqlDataSource(connectionString), MariaDbDialect.Instance),
        "postgresql" => (NpgsqlDataSource.Create(connectionString), PostgreSqlDialect.Instance),
        "sqlite" => (SqliteFactory.Instance.CreateDataSource(isReadOnly ? new SqliteConnectionStringBuilder(connectionString) { Mode = SqliteOpenMode.ReadOnly }.ToString() : connectionString), SqliteDialect.Instance),
        "sqlserver" => (SqlClientFactory.Instance.CreateDataSource(connectionString), SqlServerDialect.Instance),
        _ => (new MySqlDataSource(connectionString), MySqlDialect.Instance)
    };
}
