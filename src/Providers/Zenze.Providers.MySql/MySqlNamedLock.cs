using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Zenze.Ado;

namespace Zenze.Providers.MySql;

/// <summary>
/// Represents a named lock held on the connection of a session (MySQL <c>GET_LOCK</c>); disposing it releases the lock
/// </summary>
/// <param name="session">The session whose connection holds the lock</param>
/// <param name="name">The lock name</param>
public sealed class MySqlNamedLock(IDbSession session, string name) : IAsyncDisposable
{
    /// <summary>
    /// Holds whether the lock has already been released
    /// </summary>
    private bool _released;

    /// <summary>
    /// Gets the lock name
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Releases the lock with <c>RELEASE_LOCK</c>; releasing it again does nothing
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_released) return;
        _released = true;
        await session.ExecuteAsync("SELECT RELEASE_LOCK(@name)", new Dictionary<string, object?> { ["@name"] = Name });
    }
}
