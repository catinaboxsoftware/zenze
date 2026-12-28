using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Orm;
using Zenze.Queries.Sessions;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents a crudder hook interested only in the entities of some types, which counts the writes it sees and the times it is asked
/// </summary>
/// <param name="types">The types of the entities it is interested in</param>
public sealed class EntityTypeHook(params Type[] types) : ICrudderHook
{
    /// <summary>
    /// Gets how many writes the hook has seen
    /// </summary>
    public int Writes { get; private set; }

    /// <summary>
    /// Gets how many times the hook was asked about a type
    /// </summary>
    public List<Type> Asked { get; } = [];

    /// <inheritdoc />
    public Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken)
    {
        Writes++;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public bool AppliesTo(Type entityType)
    {
        Asked.Add(entityType);
        return types.Contains(entityType);
    }
}
