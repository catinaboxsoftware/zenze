using System;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Sessions;

namespace Zenze.Orm;

/// <summary>
/// Runs code after every write a crudder makes on the row of an entity (insert, update, delete, also of the Many methods), in the same transaction:
/// if the hook throws, the write is rolled back (inside a transaction of the caller, when the error reaches whoever opened it). Writes without entities (BulkInsertAsync, DeleteWhereAsync, queries written by hand) do not run it.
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

    /// <summary>
    /// Gets whether the hook is interested in the writes of the entities of a type: a crudder is given only the hooks that are, when it is created,
    /// so that a crudder with none writes as if there were no hooks at all, without a transaction of its own and without working out the columns written.
    /// It is asked once for each crudder created, so it must be quick and answer the same for the same type. By default a hook is interested in every entity.
    /// </summary>
    /// <param name="entityType">The type of the entities of the crudder</param>
    /// <returns>Whether the hook runs after the writes of the entities of the type</returns>
    bool AppliesTo(Type entityType) => true;
}
