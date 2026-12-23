using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries;

namespace Zenze.Migrations.SqlServer;

/// <summary>
/// Represents the history and the lock of the migrations on SQL Server: an application lock of the session, which other databases of the same server do not wait for.
/// A script is divided on the lines with <c>GO</c>, all its parts run in one transaction with its row of the history, and SQL Server undoes the DDL too when one fails.
/// The scripts run in the default schema of the user: another one is refused, since SQL Server cannot change it for a session, and goes in the names written by the scripts
/// </summary>
/// <param name="session">The session on the database</param>
/// <param name="options">The options of the migrations</param>
public sealed class SqlServerMigrationStore(QuerySession session, MigrationOptions options) : MigrationStoreBase(session, options)
{
    /// <inheritdoc />
    public override async Task AcquireLockAsync(CancellationToken cancellationToken)
    {
        //l'attesa la fa il database, quindi lascio al comando il tempo di arrivare in fondo provando a intervalli brevi invece di un'attesa unica più lunga del suo tempo massimo
        DateTime deadline = DateTime.UtcNow + Options.LockTimeout;
        while (true)
        {
            int result = await Session.GetScalarAsync<int>("DECLARE @result int; EXEC @result = sp_getapplock @Resource = @name, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 250; SELECT @result", new Dictionary<string, object?> { ["@name"] = Options.LockName }, cancellationToken);
            if (result >= 0)
            {
                return;
            }
            if (DateTime.UtcNow >= deadline)
            {
                throw new MigrationException($"The lock {Options.LockName} of the migrations is held by another instance after {Options.LockTimeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds");
            }
        }
    }

    /// <inheritdoc />
    public override async Task ReleaseLockAsync(CancellationToken cancellationToken) => await Session.ExecuteAsync("IF APPLOCK_MODE('public', @name, 'Session') <> 'NoLock' EXEC sp_releaseapplock @Resource = @name, @LockOwner = 'Session'", new Dictionary<string, object?> { ["@name"] = Options.LockName }, cancellationToken);

    /// <inheritdoc />
    /// <exception cref="NotSupportedException">Thrown always: the scripts of SQL Server run in the default schema of the user</exception>
    public override Task UseSchemaAsync(string schema, CancellationToken cancellationToken) => throw new NotSupportedException("SQL Server cannot change the schema of a session: write the schema in the names of the scripts, or connect with a user whose default schema is that one");

    /// <inheritdoc />
    public override IReadOnlyList<string> GetBatches(string sql) => SqlServerScript.GetBatches(sql);

    /// <inheritdoc />
    protected override string GetCreateTableSql()
    {
        string table = Session.Dialect.WrapTableName(Options.TableName);
        return $"IF OBJECT_ID({Session.Dialect.WrapValue(table)}, 'U') IS NULL CREATE TABLE {table} ({Session.Dialect.WrapColumnName("version")} bigint NOT NULL PRIMARY KEY, {Session.Dialect.WrapColumnName("hash")} char(64) NOT NULL, {Session.Dialect.WrapColumnName("executionDateTime")} datetime2 NOT NULL)";
    }
}
