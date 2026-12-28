using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.Providers.MySql;

/// <summary>
/// Provides named locks of MySQL (<c>GET_LOCK</c>) on a session: shared by every process and instance that uses the same server,
/// to make them exclude each other around a piece of work (e.g. a scheduled job that must not run twice at the same time)
/// </summary>
public static class MySqlIDbSessionExtensions
{
    /// <summary>
    /// Holds the maximum length of a lock name in MySQL
    /// </summary>
    private const int MAX_LOCK_NAME_LENGTH = 64;

    /// <summary>
    /// Provides the named locks on a session
    /// </summary>
    /// <param name="session">The database session</param>
    extension(IDbSession session)
    {
        /// <summary>
        /// Takes a named lock on the connection of the session, waiting up to the given time.
        /// The lock belongs to the connection: it stays held while the connection is open and is released by the server if the connection closes,
        /// so keep the session open, and its connection alive, for the whole protected work.
        /// </summary>
        /// <param name="name">The lock name, the same for every caller that must be excluded; a name longer than 64 characters, the limit of MySQL, is replaced by its SHA-256 in hexadecimal, which has 64</param>
        /// <param name="timeout">The maximum wait, not negative, rounded up to the second; <see cref="TimeSpan.Zero"/> tries once</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>The lock, which releases it when disposed, or null if the wait expired</returns>
        /// <exception cref="ArgumentException">Thrown when the name is empty</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the timeout is negative</exception>
        /// <exception cref="InvalidOperationException">Thrown when the server could not take the lock because of an error</exception>
        public async Task<MySqlNamedLock?> AcquireLockAsync(string name, TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("The lock name cannot be empty", nameof(name));
            if (timeout < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The timeout cannot be negative");

            //accorcio un nome oltre il limite del server al suo SHA-256, che ha 64 caratteri: due nomi lunghi diversi restano diversi
            if (name.Length > MAX_LOCK_NAME_LENGTH) name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)));

            //GET_LOCK restituisce 1 se ottiene il lock, 0 se l'attesa scade e NULL per un errore
            long seconds = (long)Math.Ceiling(timeout.TotalSeconds);
            Dictionary<string, object?> parameters = new() { ["@name"] = name, ["@timeout"] = seconds };
            long? result = await session.GetScalarAsync<long?>("SELECT GET_LOCK(@name, @timeout)", parameters, cancellationToken);
            if (result == null) throw new InvalidOperationException($"MySQL could not take the lock '{name}'");
            return result == 1 ? new MySqlNamedLock(session, name) : null;
        }

        /// <summary>
        /// Runs a piece of work holding a named lock, which is released when the work ends or fails
        /// </summary>
        /// <param name="name">The lock name, as in <see cref="AcquireLockAsync"/></param>
        /// <param name="timeout">The maximum wait for the lock, as in <see cref="AcquireLockAsync"/></param>
        /// <param name="work">The work to run with the lock held</param>
        /// <param name="cancellationToken">Cancels the wait for the lock, and is passed to the work</param>
        /// <returns>True if the work ran, false if the wait expired and the work did not run</returns>
        /// <exception cref="ArgumentNullException">Thrown when the work is null</exception>
        /// <exception cref="ArgumentException">Thrown when the name is empty</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the timeout is negative</exception>
        /// <exception cref="InvalidOperationException">Thrown when the server could not take the lock because of an error</exception>
        public async Task<bool> RunLockedAsync(string name, TimeSpan timeout, Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(work);

            await using MySqlNamedLock? held = await session.AcquireLockAsync(name, timeout, cancellationToken);
            if (held == null) return false;
            await work(cancellationToken);
            return true;
        }
    }
}
