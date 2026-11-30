using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries;

namespace Zenze.Orm;

/// <summary>
/// Code run after every write a crudder makes on the row of an entity (insert, update, delete, also of the Many methods), in the same transaction:
/// if the hook throws, the write is rolled back (on a session over an external connection, only when the caller opened a transaction). Writes without entities (BulkInsertAsync, DeleteWhereAsync, queries written by hand) do not run it.
/// It is an interface because the application provides the hooks (e.g. the activity log of the changes), more of them, registered on the <see cref="CrudderFactory"/>.
/// </summary>
public interface ICrudderHook
{
    /// <summary>
    /// Runs after a write, in its transaction
    /// </summary>
    /// <param name="change">The write, with the entity and the columns written</param>
    /// <param name="session">The session of the crudder, to write in the same transaction (e.g. an activity log row)</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken);
}
