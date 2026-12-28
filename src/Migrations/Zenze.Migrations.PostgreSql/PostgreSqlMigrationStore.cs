using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Sessions;

namespace Zenze.Migrations.PostgreSql;

/// <summary>
/// Represents the history and the lock of the migrations on PostgreSQL: an advisory lock of the session on the hash of the name of the lock, the schema chosen with the search path.
/// PostgreSQL runs DDL in transactions, so a script that fails is undone together with its row of the history.
/// </summary>
/// <param name="session">The session on the database</param>
/// <param name="options">The options of the migrations</param>
public sealed class PostgreSqlMigrationStore(QuerySession session, MigrationOptions options) : MigrationStoreBase(session, options)
{
    /// <summary>
    /// Holds how long to wait between two attempts to take the lock
    /// </summary>
    private static readonly TimeSpan _retryDelay = TimeSpan.FromMilliseconds(250);

    /// <inheritdoc />
    public override async Task AcquireLockAsync(CancellationToken cancellationToken)
    {
        //provo a prendere il lock finché scade l'attesa, perché pg_advisory_lock aspetterebbe senza limite
        DateTime deadline = DateTime.UtcNow + Options.LockTimeout;
        while (true)
        {
            bool acquired = await Session.GetScalarAsync<bool>("SELECT pg_try_advisory_lock(hashtext(@name))", new Dictionary<string, object?> { ["@name"] = Options.LockName }, cancellationToken);
            if (acquired) return;
            if (DateTime.UtcNow >= deadline) throw new MigrationException($"The lock {Options.LockName} of the migrations is held by another instance after {Options.LockTimeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds");
            await Task.Delay(_retryDelay, cancellationToken);
        }
    }

    /// <inheritdoc />
    public override async Task ReleaseLockAsync(CancellationToken cancellationToken) => await Session.GetScalarAsync<bool>("SELECT pg_advisory_unlock(hashtext(@name))", new Dictionary<string, object?> { ["@name"] = Options.LockName }, cancellationToken);

    /// <inheritdoc />
    public override async Task SetSchemaAsync(string schema, CancellationToken cancellationToken) => await Session.ExecuteAsync($"SET search_path TO {Session.Dialect.WrapTableName(schema)}", null, cancellationToken);

    /// <inheritdoc />
    protected override string GetCreateTableSql() => $"CREATE TABLE IF NOT EXISTS {Session.Dialect.WrapTableName(Options.TableName)} ({Session.Dialect.WrapColumnName("version")} bigint NOT NULL PRIMARY KEY, {Session.Dialect.WrapColumnName("hash")} char(64) NOT NULL, {Session.Dialect.WrapColumnName("executionDateTime")} timestamptz NOT NULL)";
}
