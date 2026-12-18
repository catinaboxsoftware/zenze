using System;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace Zenze.Ado;

/// <summary>
/// Begins, ends and shows the transactions of another data access library that shares its connection with a <see cref="DbSession"/> (e.g. the transactions of its context),
/// so that the session joins the transaction in progress and, when there is none, opens one that the library knows about
/// </summary>
public interface IExternalTransactionManager
{
    /// <summary>
    /// Gets the transaction open on the shared connection at this moment, or null when there is none
    /// </summary>
    DbTransaction? Current { get; }

    /// <summary>
    /// Begins a transaction on the shared connection, which becomes <see cref="Current"/>
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    Task BeginAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Begins a transaction with an isolation level on the shared connection, which becomes <see cref="Current"/>
    /// </summary>
    /// <param name="isolationLevel">The isolation level, or <see cref="IsolationLevel.Unspecified"/> for the one of a transaction begun without a level</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    /// <exception cref="NotSupportedException">Thrown when this manager, written before the isolation level was added, does not implement it</exception>
    Task BeginAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken = default) => isolationLevel == IsolationLevel.Unspecified ? BeginAsync(cancellationToken) : throw new NotSupportedException($"{GetType().Name} does not choose the isolation level of a transaction: implement BeginAsync with the level");

    /// <summary>
    /// Commits the transaction begun by <c>BeginAsync</c>
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back the transaction begun by <c>BeginAsync</c>
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    Task RollbackAsync(CancellationToken cancellationToken = default);
}
