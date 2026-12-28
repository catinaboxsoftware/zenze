using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Sessions;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Reads the schema of a database; there is one implementation for each database, in its scaffolding package (e.g. Zenze.Scaffolding.MySql)
/// </summary>
public interface ISchemaReader
{
    /// <summary>
    /// Reads the schema of the current database of the session
    /// </summary>
    /// <param name="session">The session, connected to the database to read</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The schema</returns>
    Task<DatabaseSchema> GetSchemaAsync(QuerySession session, CancellationToken cancellationToken = default);
}
