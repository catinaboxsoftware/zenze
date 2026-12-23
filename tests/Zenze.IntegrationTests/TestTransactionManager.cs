using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.IntegrationTests;

/// <summary>
/// Plays the part of the transactions of another data access library on a shared connection: it begins, commits and rolls back one transaction at a time
/// </summary>
/// <param name="connection">The shared connection</param>
public sealed class TestTransactionManager(DbConnection connection) : IExternalTransactionManager
{
    /// <summary>
    /// Holds the transaction in progress, or null
    /// </summary>
    private DbTransaction? _current;

    /// <inheritdoc />
    public DbTransaction? Current => _current;

    /// <summary>
    /// Gets the isolation level asked for the last transaction
    /// </summary>
    public IsolationLevel IsolationLevel { get; private set; }

    /// <inheritdoc />
    public async Task BeginAsync(TransactionOptions options, CancellationToken cancellationToken = default)
    {
        IsolationLevel = options.IsolationLevel;
        _current = await connection.BeginTransactionAsync(options.IsolationLevel, cancellationToken);
    }

    /// <inheritdoc />
    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        DbTransaction? transaction = _current;
        _current = null;
        if (transaction != null) await transaction.CommitAsync(cancellationToken);
        if (transaction != null) await transaction.DisposeAsync();
    }

    /// <inheritdoc />
    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        DbTransaction? transaction = _current;
        _current = null;
        if (transaction != null) await transaction.RollbackAsync(cancellationToken);
        if (transaction != null) await transaction.DisposeAsync();
    }
}
