using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.IntegrationTests;

/// <summary>
/// Plays the part of a transaction manager written before the isolation level was added: it implements only the methods without a level
/// </summary>
/// <param name="manager">The manager that does the work</param>
public sealed class LevelUnawareTransactionManager(TestTransactionManager manager) : IExternalTransactionManager
{
    /// <inheritdoc />
    public DbTransaction? Current => manager.Current;

    /// <inheritdoc />
    public Task BeginAsync(CancellationToken cancellationToken = default) => manager.BeginAsync(cancellationToken);

    /// <inheritdoc />
    public Task CommitAsync(CancellationToken cancellationToken = default) => manager.CommitAsync(cancellationToken);

    /// <inheritdoc />
    public Task RollbackAsync(CancellationToken cancellationToken = default) => manager.RollbackAsync(cancellationToken);
}
