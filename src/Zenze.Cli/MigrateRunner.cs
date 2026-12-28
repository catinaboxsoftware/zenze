using System.Data.Common;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Migrations;
using Zenze.Migrations.MariaDb;
using Zenze.Migrations.MySql;
using Zenze.Migrations.PostgreSql;
using Zenze.Migrations.Sqlite;
using Zenze.Migrations.SqlServer;
using Zenze.Queries.Dialects;
using Zenze.Queries.Sessions;

namespace Zenze.Cli;

/// <summary>
/// Runs the <c>zenze migrate</c> command: applies the scripts not yet applied to the database of the connection, then reports how many
/// </summary>
public static class MigrateRunner
{
    /// <summary>
    /// Runs the command
    /// </summary>
    /// <param name="arguments">The arguments of the command</param>
    /// <param name="output">Where the report is written (e.g. the console)</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The exit code: 0 when the database is migrated</returns>
    public static async Task<int> RunAsync(MigrateArguments arguments, TextWriter output, CancellationToken cancellationToken = default)
    {
        //apro la sessione sul database della connessione, con il driver e il dialetto del database scelto
        (DbDataSource source, SqlDialectBase dialect) = ProviderConnections.Create(arguments.Provider, arguments.ConnectionString, isReadOnly: false);
        await using DbDataSource dataSource = source;
        await using QuerySession session = new(dataSource, dialect);

        //applico gli script nuovi e riporto quanti
        MigrationOptions options = new() { Directory = arguments.Directory, TableName = arguments.TableName, LockName = arguments.LockName, LockTimeout = arguments.LockTimeout };
        _ = arguments.Provider switch
        {
            "mariadb" => options.UseMariaDb(),
            "postgresql" => options.UsePostgreSql(),
            "sqlite" => options.UseSqlite(),
            "sqlserver" => options.UseSqlServer(),
            _ => options.UseMySql()
        };
        int applied = await new MigrationRunner(options).ApplyAsync(new MigrationTarget(arguments.Schema ?? "database", session) { Schema = arguments.Schema }, cancellationToken);
        await output.WriteLineAsync($"{applied} migration scripts applied from {Path.GetFullPath(arguments.Directory)}");
        return 0;
    }
}
