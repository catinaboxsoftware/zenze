using System;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Sessions;

namespace Zenze.Migrations.Sqlite;

/// <summary>
/// Represents the history of the migrations on SQLite. There is no lock between instances: each script runs in an immediate transaction, which SQLite gives to one connection at a time,
/// and inside it the history is read again, so a script applied meanwhile by another instance is skipped. The scripts run in the main database: a schema is refused.
/// </summary>
/// <param name="session">The session on the database</param>
/// <param name="options">The options of the migrations</param>
public sealed class SqliteMigrationStore(QuerySession session, MigrationOptions options) : MigrationStoreBase(session, options)
{
    /// <inheritdoc />
    public override Task AcquireLockAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public override Task ReleaseLockAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Thrown always: the scripts of SQLite run in the main database of the connection</exception>
    public override Task SetSchemaAsync(string schema, CancellationToken cancellationToken) => throw new NotSupportedException("The migrations of SQLite run in the main database of the connection: give each database its own file and connection string");

    /// <inheritdoc />
    protected override string GetCreateTableSql() => $"CREATE TABLE IF NOT EXISTS {Session.Dialect.WrapTableName(Options.TableName)} ({Session.Dialect.WrapColumnName("version")} INTEGER NOT NULL PRIMARY KEY, {Session.Dialect.WrapColumnName("hash")} TEXT NOT NULL, {Session.Dialect.WrapColumnName("executionDateTime")} DATETIME NOT NULL)";
}
