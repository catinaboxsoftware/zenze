using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Sessions;

namespace Zenze.Migrations.MySql;

/// <summary>
/// Represents the history and the lock of the migrations on MySQL (and on MariaDB, through its own package): a named lock of the server (<c>GET_LOCK</c>), the database of the schema chosen with <c>USE</c>.
/// MySQL commits the DDL statements by itself, so a script with DDL that fails halfway stays applied halfway: keep one change of the schema for each script.
/// </summary>
/// <param name="session">The session on the database</param>
/// <param name="options">The options of the migrations</param>
public class MySqlMigrationStore(QuerySession session, MigrationOptions options) : MigrationStoreBase(session, options)
{
    /// <inheritdoc />
    public override async Task AcquireLockAsync(CancellationToken cancellationToken)
    {
        //chiedo il lock con nome, che GET_LOCK concede con 1 e nega con 0 allo scadere dell'attesa
        int seconds = (int)Math.Ceiling(Options.LockTimeout.TotalSeconds);
        long? acquired = await Session.GetScalarAsync<long?>("SELECT GET_LOCK(@name, @seconds)", new Dictionary<string, object?> { ["@name"] = Options.LockName, ["@seconds"] = seconds }, cancellationToken);
        if (acquired != 1) throw new MigrationException($"The lock {Options.LockName} of the migrations is held by another instance after {seconds.ToString(CultureInfo.InvariantCulture)} seconds");
    }

    /// <inheritdoc />
    public override async Task ReleaseLockAsync(CancellationToken cancellationToken) => await Session.GetScalarAsync<long?>("SELECT RELEASE_LOCK(@name)", new Dictionary<string, object?> { ["@name"] = Options.LockName }, cancellationToken);

    /// <inheritdoc />
    public override Task SetSchemaAsync(string schema, CancellationToken cancellationToken) => Session.ChangeDatabaseAsync(schema, cancellationToken);

    /// <inheritdoc />
    protected override string GetCreateTableSql() => $"CREATE TABLE IF NOT EXISTS {Session.Dialect.WrapTableName(Options.TableName)} ({Session.Dialect.WrapColumnName("version")} int unsigned NOT NULL, {Session.Dialect.WrapColumnName("hash")} char(64) NOT NULL, {Session.Dialect.WrapColumnName("executionDateTime")} datetime NOT NULL, PRIMARY KEY ({Session.Dialect.WrapColumnName("version")})) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4";
}
