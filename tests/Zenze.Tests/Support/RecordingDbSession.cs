using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.Tests.Support;

/// <summary>
/// In-memory session that records the SQL it receives, without a database: commands return one affected row, reads no rows and scalars their default.
/// Commands and readers are not supported, since they need a real connection.
/// </summary>
public sealed class RecordingDbSession : IDbSession
{
    /// <summary>
    /// Gets the SQL received, in order
    /// </summary>
    public List<string> Sql { get; } = [];

    /// <inheritdoc />
    public DbTransaction? CurrentTransaction => null;

    /// <inheritdoc />
    public bool InTransaction => false;

    /// <inheritdoc />
    public Task<DbCommand> GetCommandAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The recording session has no connection");

    /// <inheritdoc />
    public Task BeginTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task CommitTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task RollbackTransactionAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task RunInTransactionAsync(Func<CancellationToken, Task> action, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default) => action(cancellationToken);

    /// <inheritdoc />
    public Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<int> ExecuteAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(1);
    }

    /// <inheritdoc />
    public Task<TValue?> GetScalarAsync<TValue>(string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(default(TValue));
    }

    /// <inheritdoc />
    public bool CanBatch => false;

    /// <inheritdoc />
    public Task<DbBatchReader> GetBatchReaderAsync(IReadOnlyList<(string Sql, IReadOnlyDictionary<string, object?>? Parameters)> commands, CancellationToken cancellationToken = default) => throw new NotSupportedException("The recording session has no connection");

    /// <inheritdoc />
    public Task<DbCommandReader> GetReaderAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default) => throw new NotSupportedException("The recording session has no connection");

    /// <inheritdoc />
    public Task<List<TRow>> GetRowsAsync<TRow>(string sql, Func<DbDataReader, TRow> hydrate, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(new List<TRow>());
    }

    /// <inheritdoc />
    public Task<DataSet> GetDataSetAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(new DataSet());
    }

    /// <inheritdoc />
    public Task<DataTable> GetDataTableAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(new DataTable());
    }

    /// <inheritdoc />
    public Task<DataView> GetDataViewAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult(new DataView());
    }

    /// <inheritdoc />
    public Task<DataRowView?> GetDataRowViewAsync(string sql, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        Sql.Add(sql);
        return Task.FromResult<DataRowView?>(null);
    }

    /// <inheritdoc />
    public Task AfterCommitAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default) => action(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
