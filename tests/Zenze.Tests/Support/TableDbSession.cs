using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents an in-memory session that gives the rows of a data table to the functions that read them, without a database: the result of every read is the table.
/// Commands and readers are not supported, since they need a real connection.
/// </summary>
/// <param name="table">The table whose rows every read gives</param>
public sealed class TableDbSession(DataTable table) : IDbSession
{
    /// <summary>
    /// Gets the SQL received, in order
    /// </summary>
    public List<string> Sql { get; } = [];

    /// <summary>
    /// Gets the parameter dictionaries received by row reads, in order
    /// </summary>
    public List<IReadOnlyDictionary<string, object?>?> RowParameters { get; } = [];

    /// <inheritdoc />
    public DbTransaction? CurrentTransaction => null;

    /// <inheritdoc />
    public bool InTransaction => false;

    /// <inheritdoc />
    public bool PrepareCommands { get; set; }

    /// <inheritdoc />
    public Task<DbCommand> GetCommandAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The table session has no connection");

    /// <inheritdoc />
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task BeginTransactionAsync(TransactionOptions options, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => action(cancellationToken);

    /// <inheritdoc />
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, TransactionOptions options, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => action(cancellationToken);

    /// <inheritdoc />
    public Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(1);
    }

    /// <inheritdoc />
    public Task<TValue?> GetScalarAsync<TValue>(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(default(TValue));
    }

    /// <inheritdoc />
    public bool CanBatch => false;

    /// <inheritdoc />
    public Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands, BatchOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The table session has no connection");

    /// <inheritdoc />
    public Task<DbCommandReader> GetReaderAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The table session has no connection");

    /// <inheritdoc />
    public Task<List<TRow>> GetRowsAsync<TRow>(string sql, Func<DbDataReader, TRow> hydrate, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        RowParameters.Add(options?.Parameters);
        using DataTableReader reader = table.CreateDataReader();
        List<TRow> rows = [];
        while (reader.Read())
        {
            rows.Add(hydrate(reader));
        }
        return Task.FromResult(rows);
    }

    /// <inheritdoc />
    public Task<DataSet> GetDataSetAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(new DataSet());
    }

    /// <inheritdoc />
    public Task<DataTable> GetDataTableAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(new DataTable());
    }

    /// <inheritdoc />
    public Task<DataView> GetDataViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(new DataView());
    }

    /// <inheritdoc />
    public Task<DataRowView?> GetDataRowViewAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult<DataRowView?>(null);
    }

    /// <inheritdoc />
    public Task BeforeCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => action(cancellationToken);

    /// <inheritdoc />
    public Task AfterRollbackAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task AfterCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => action(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
