using System;
using System.Collections.Generic;
using System.Globalization;

namespace Zenze.Cli;

/// <summary>
/// Represents the arguments of the <c>zenze migrate</c> command
/// </summary>
/// <param name="ConnectionString">The connection string of the database to migrate</param>
/// <param name="Provider">The database: <c>mysql</c>, <c>mariadb</c>, <c>postgresql</c>, <c>sqlite</c> or <c>sqlserver</c></param>
/// <param name="Directory">The directory of the scripts</param>
/// <param name="Schema">The schema the scripts run in, or null for the one of the connection</param>
/// <param name="TableName">The history table</param>
/// <param name="LockName">The name of the lock between instances</param>
/// <param name="LockTimeout">How long to wait for the lock</param>
public sealed record MigrateArguments(string ConnectionString, string Provider, string Directory, string? Schema, string TableName, string LockName, TimeSpan LockTimeout)
{
    /// <summary>
    /// Holds the usage of the command, shown when the arguments are wrong
    /// </summary>
    public const string USAGE = """
        Usage: zenze migrate --provider <name> --directory <directory> [options]

        Applies the SQL scripts of a directory (N.sql or N_name.sql, in the order of N) that the database has not applied yet,
        checking that the scripts applied are still there and unchanged.

        Options:
          --connection <string>     The connection string; by default the ZENZE_CONNECTION environment variable
          --provider <name>         The database, required: mysql, mariadb, postgresql, sqlite or sqlserver
          --directory <directory>   The directory of the scripts, required
          --schema <schema>         The schema the scripts run in (the database on MySQL and MariaDB); by default the one of the connection;
                                    refused on SQLite and SQL Server
          --table <name>            The history table (default _zenze_migration)
          --lock-name <name>        The name of the lock between instances (default zenze_migration)
          --lock-timeout <seconds>  How long to wait for the lock held by another instance (default 30)
          --help                    Shows this usage
        """;

    /// <summary>
    /// Reads the arguments of the command line
    /// </summary>
    /// <param name="args">The arguments, starting with the command name <c>migrate</c></param>
    /// <param name="environmentConnectionString">The connection string of the environment, used when <c>--connection</c> is missing, or null</param>
    /// <returns>The arguments</returns>
    /// <exception cref="ArgumentException">Thrown when the command is not <c>migrate</c>, an option is unknown or misses its value, or a required option is missing</exception>
    public static MigrateArguments Parse(IReadOnlyList<string> args, string? environmentConnectionString)
    {
        if (args.Count == 0 || args[0] != "migrate") throw new ArgumentException("The command must be migrate");

        //leggo le opzioni con il loro valore
        string? connectionString = environmentConnectionString;
        string? provider = null;
        string? directory = null;
        string? schema = null;
        string tableName = "_zenze_migration";
        string lockName = "zenze_migration";
        TimeSpan lockTimeout = TimeSpan.FromSeconds(30);
        for (int i = 1; i < args.Count; i++)
        {
            string option = args[i];
            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"The option {option} needs a value");
            string value = args[++i];
            switch (option)
            {
                case "--connection":
                    connectionString = value;
                    break;
                case "--provider":
                    provider = value.ToLowerInvariant() switch
                    {
                        "mysql" => "mysql",
                        "mariadb" => "mariadb",
                        "postgresql" or "postgres" => "postgresql",
                        "sqlite" => "sqlite",
                        "sqlserver" or "mssql" => "sqlserver",
                        _ => throw new ArgumentException($"The provider {value} is not supported: use mysql, mariadb, postgresql, sqlite or sqlserver")
                    };
                    break;
                case "--directory":
                    directory = value;
                    break;
                case "--schema":
                    schema = value;
                    break;
                case "--table":
                    tableName = String.IsNullOrWhiteSpace(value) ? throw new ArgumentException("The history table cannot be empty") : value;
                    break;
                case "--lock-name":
                    lockName = String.IsNullOrWhiteSpace(value) ? throw new ArgumentException("The name of the lock cannot be empty") : value;
                    break;
                case "--lock-timeout":
                    lockTimeout = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) ? TimeSpan.FromSeconds(seconds) : throw new ArgumentException($"The lock timeout {value} is not a number of seconds");
                    break;
                default:
                    throw new ArgumentException($"The option {option} is unknown");
            }
        }

        //verifico le opzioni obbligatorie
        if (String.IsNullOrWhiteSpace(connectionString)) throw new ArgumentException("The connection string is missing: pass --connection or set ZENZE_CONNECTION");
        if (provider == null) throw new ArgumentException("The option --provider is missing: use mysql, mariadb, postgresql, sqlite or sqlserver");
        if (String.IsNullOrWhiteSpace(directory)) throw new ArgumentException("The option --directory is missing");
        return new MigrateArguments(connectionString, provider, directory, String.IsNullOrWhiteSpace(schema) ? null : schema, tableName, lockName, lockTimeout);
    }
}
