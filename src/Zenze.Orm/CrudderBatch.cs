using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;
using Zenze.Queries.Mapping;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.Orm;

/// <summary>
/// Collects the reads of more crudders and runs them in one round trip when the driver supports batches (<see cref="IDbSession.CanBatch"/>), one after the other otherwise.
/// A batch is used once: create it, add the selects, execute it and read the rows of each <see cref="BatchRows{TEntity}"/>.
/// </summary>
/// <param name="session">The database session, with the dialect that builds the queries</param>
public sealed class CrudderBatch(QuerySession session)
{
    /// <summary>
    /// Holds the reads of the batch, each with the way to run it in the batch and alone
    /// </summary>
    private readonly List<(SelectQuery Query, Func<DbDataReader, CancellationToken, Task> ReadFrom, Func<CancellationToken, Task> RunAlone)> _reads = [];
    /// <summary>
    /// Holds whether the batch has already run
    /// </summary>
    private bool _isExecuted;

    /// <summary>
    /// Adds the select of a crudder to the batch, usually created with <see cref="ReaderBase{TSelf, TTableMap, TEntity}.CreateSelectQuery"/>
    /// </summary>
    /// <typeparam name="TSelf">The crudder, or the reader of a view</typeparam>
    /// <typeparam name="TTableMap">The map of the table</typeparam>
    /// <typeparam name="TEntity">The entity of the table</typeparam>
    /// <param name="crudder">The crudder, or the reader of a view, that reads the rows as entities</param>
    /// <param name="query">The select, with the columns of the map of the crudder</param>
    /// <returns>The holder of the entities, available after <see cref="ExecuteAsync"/></returns>
    /// <exception cref="ArgumentNullException">Thrown when the crudder or the query is null</exception>
    /// <exception cref="InvalidOperationException">Thrown when the batch was already executed</exception>
    public BatchRows<TEntity> Add<TSelf, TTableMap, TEntity>(ReaderBase<TSelf, TTableMap, TEntity> crudder, SelectQuery query) where TSelf : ReaderBase<TSelf, TTableMap, TEntity> where TTableMap : TableMapBase, ITableMap<TTableMap> where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(crudder);
        ArgumentNullException.ThrowIfNull(query);
        if (_isExecuted) throw new InvalidOperationException("The batch was already executed: create another one to read more rows");
        BatchRows<TEntity> rows = new();
        _reads.Add((query, async (reader, token) => rows.SetRows(await crudder.ReadRowsAsync(reader, token)), async token => rows.SetRows(await crudder.ReadRowsAsync(query, token))));
        return rows;
    }

    /// <summary>
    /// Runs the selects added, in one round trip when the driver supports batches and one after the other otherwise, and fills the <see cref="BatchRows{TEntity}"/> of each
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <exception cref="InvalidOperationException">Thrown when the batch was already executed</exception>
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (_isExecuted) throw new InvalidOperationException("The batch was already executed: create another one to read more rows");
        _isExecuted = true;
        if (_reads.Count == 0) return;

        //con un solo select o senza batch nel driver eseguo le letture una alla volta
        if (_reads.Count == 1 || !session.CanBatch)
        {
            foreach ((SelectQuery _, Func<DbDataReader, CancellationToken, Task> _, Func<CancellationToken, Task> runAlone) in _reads)
            {
                await runAlone(cancellationToken);
            }
            return;
        }
        await using DbBatchReader batchReader = await session.GetBatchReaderAsync([.. _reads.Select(read => (IQuery)read.Query)], cancellationToken: cancellationToken);
        for (int i = 0; i < _reads.Count; i++)
        {
            if (i > 0) await batchReader.Reader.NextResultAsync(cancellationToken);
            await _reads[i].ReadFrom(batchReader.Reader, cancellationToken);
        }
    }
}
