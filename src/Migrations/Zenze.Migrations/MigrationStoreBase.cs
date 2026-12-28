using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.Migrations;

/// <summary>
/// Represents the history table and the lock of the migrations on one database, extended by the package of each database (e.g. Zenze.Migrations.MySql):
/// what changes between the databases is the lock, the type of the columns and how the schema is chosen;
/// the history is read and written with the query builder, in the dialect of the session. The columns keep the names of the existing histories: <c>version</c>, <c>hash</c>, <c>executionDateTime</c>.
/// </summary>
/// <param name="session">The session on the database</param>
/// <param name="options">The options of the migrations</param>
public abstract class MigrationStoreBase(QuerySession session, MigrationOptions options)
{
    /// <summary>
    /// Gets the session on the database
    /// </summary>
    protected QuerySession Session { get; } = session;

    /// <summary>
    /// Gets the options of the migrations
    /// </summary>
    protected MigrationOptions Options { get; } = options;

    /// <summary>
    /// Takes the lock of the migrations, waiting for another instance up to the timeout of the options
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    /// <exception cref="MigrationException">Thrown when the lock is still held by another instance after the timeout</exception>
    public abstract Task AcquireLockAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Releases the lock of the migrations
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    public abstract Task ReleaseLockAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Makes the scripts run in a schema
    /// </summary>
    /// <param name="schema">The schema</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    public abstract Task SetSchemaAsync(string schema, CancellationToken cancellationToken);

    /// <summary>
    /// Divides a script in the parts to run one after the other, in the same transaction: by default the whole script, which the database runs as it is
    /// </summary>
    /// <param name="sql">The text of the script</param>
    /// <returns>The parts, in order</returns>
    public virtual IReadOnlyList<string> GetBatches(string sql) => [sql];

    /// <summary>
    /// Gets the statement that creates the history table when it is missing
    /// </summary>
    /// <returns>The statement</returns>
    protected abstract string GetCreateTableSql();

    /// <summary>
    /// Creates the history table when it is missing
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    public async Task EnsureCreatedAsync(CancellationToken cancellationToken) => await Session.ExecuteAsync(GetCreateTableSql(), null, cancellationToken);

    /// <summary>
    /// Reads the scripts applied, by number
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The scripts applied</returns>
    public async Task<IReadOnlyDictionary<uint, MigrationRecord>> GetAppliedAsync(CancellationToken cancellationToken)
    {
        SelectQuery historyQuery = Query
            .Select("version", "hash", "executionDateTime")
            .From(Options.TableName)
            .OrderBy("version");
        List<MigrationRecord> records = await Session.GetRowsAsync(historyQuery, reader => new MigrationRecord(Convert.ToUInt32(reader.GetValue(0)), reader.GetString(1).Trim(), DateTime.SpecifyKind(reader.GetDateTime(2), DateTimeKind.Utc)), cancellationToken);
        return records.ToDictionary(record => record.Version);
    }

    /// <summary>
    /// Gets whether a script is already in the history, read again in the transaction of the script in case another instance applied it meanwhile
    /// </summary>
    /// <param name="version">The number of the script</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>True if the script is applied</returns>
    public async Task<bool> IsAppliedAsync(uint version, CancellationToken cancellationToken)
    {
        SelectQuery countQuery = Query
            .Select(SqlExpression.Count())
            .From(Options.TableName)
            .Where(new PredicateCollection().AddComparison("version", (long)version));
        return await Session.GetScalarAsync<long>(countQuery, cancellationToken) > 0;
    }

    /// <summary>
    /// Writes a script in the history, as applied now
    /// </summary>
    /// <param name="script">The script</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    public async Task AddRecordAsync(MigrationScript script, CancellationToken cancellationToken)
    {
        InsertQuery recordQuery = Query
            .InsertInto(Options.TableName)
            .Values(("version", (long)script.Version), ("hash", script.Hash), ("executionDateTime", DateTime.UtcNow));
        await Session.ExecuteAsync(recordQuery, cancellationToken);
    }
}
