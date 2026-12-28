using System.Threading;
using System.Threading.Tasks;
using Zenze.Orm;
using Zenze.Queries.Sessions;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents a crudder hook that does nothing, to check how the hooks are registered
/// </summary>
public sealed class NoHook : ICrudderHook
{
    /// <inheritdoc />
    public Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken) => Task.CompletedTask;
}
