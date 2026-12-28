using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Orm;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.IntegrationTests;

/// <summary>
/// Represents a crudder hook that collects the writes of a transaction and writes them together just before its commit, as an activity log does
/// </summary>
public sealed class PendingChangesHook : ICrudderHook
{
    /// <summary>
    /// Holds the writes not yet logged
    /// </summary>
    private readonly List<string> _pending = [];

    /// <inheritdoc />
    public async Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken)
    {
        //alla prima scrittura della transazione chiedo di scrivere il log prima del commit, quando ci saranno tutte, e di dimenticarle se la transazione viene annullata
        _pending.Add($"{change.Action} {string.Join(",", change.PrimaryKey)}");
        if (_pending.Count == 1)
        {
            await session.BeforeCommitAsync(async ct =>
            {
                InsertQuery logQuery = new InsertQuery().Into("commit_log");
                for (int index = 0; index < _pending.Count; index++)
                {
                    if (index > 0) logQuery.NextRow();
                    logQuery.Values(("note", _pending[index]));
                }
                _pending.Clear();
                await session.ExecuteAsync(logQuery, ct);
            }, cancellationToken);
            await session.AfterRollbackAsync(_ =>
            {
                _pending.Clear();
                return Task.CompletedTask;
            }, cancellationToken);
        }
    }
}
