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
    /// Commits the transaction begun by <see cref="BeginAsync"/>
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Rolls back the transaction begun by <see cref="BeginAsync"/>
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The task</returns>
    Task RollbackAsync(CancellationToken cancellationToken = default);
}
