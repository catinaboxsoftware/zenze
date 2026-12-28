using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Orm;
using Zenze.Queries.Sessions;

namespace Zenze.IntegrationTests;

/// <summary>
/// Represents a crudder hook that records the writes it sees, and can fail to show that the write is rolled back
/// </summary>
public sealed class RecordingHook : ICrudderHook
{
    /// <summary>
    /// Gets the writes seen, in order
    /// </summary>
    public List<CrudderChange> Changes { get; } = [];

    /// <summary>
    /// Gets or sets whether the hook throws after recording the write
    /// </summary>
    public bool Fails { get; set; }

    /// <inheritdoc />
    public Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken)
    {
        Changes.Add(change);
        return Fails ? throw new InvalidOperationException("The hook failed") : Task.CompletedTask;
    }
}
