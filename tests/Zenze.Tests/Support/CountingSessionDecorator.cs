using System;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents a decorator that counts the commands run as text and the transactions run with an action, and leaves every other member to its base
/// </summary>
/// <param name="session">The session to wrap</param>
public sealed class CountingSessionDecorator(IDbSession session) : DbSessionDecoratorBase(session)
{
    /// <summary>
    /// Gets how many commands were run as text
    /// </summary>
    public int Executed { get; private set; }

    /// <summary>
    /// Gets how many actions were run in a transaction
    /// </summary>
    public int Transactions { get; private set; }

    /// <inheritdoc />
    public override Task RunInTransactionAsync(Func<CancellationToken, Task> action, TransactionOptions options, Func<Exception, CancellationToken, Task<bool>>? exceptionHandler = null, CancellationToken cancellationToken = default)
    {
        Transactions++;
        return base.RunInTransactionAsync(action, options, exceptionHandler, cancellationToken);
    }

    /// <inheritdoc />
    public override Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        Executed++;
        return base.ExecuteAsync(sql, options, cancellationToken);
    }
}
