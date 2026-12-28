using System.Collections.Generic;
using Zenze.Queries.Dialects;

namespace Zenze.Queries.Statements;

/// <summary>
/// Represents a query that can be executed against a data source. As a <see cref="IQueryStub"/> it can also be nested in other queries (e.g. as a subquery).
/// It is the non-generic handle of every query type (SELECT, INSERT, UPDATE, DELETE), used wherever a nested query is accepted.
/// </summary>
public interface IQuery : IQueryStub
{
    /// <summary>
    /// Gets the parameters explicitly referenced by raw parts of the query (e.g. <c>SelectRaw("x = @myParam")</c>).
    /// They are added to the build context when the query is written.
    /// </summary>
    Dictionary<string, object?> Parameters { get; }

    /// <summary>
    /// Gets whether the session prepares the query on the server before running it: null leaves the choice to the session
    /// </summary>
    /// <returns>True to prepare the query, false to run it without preparing it, null for the choice of the session</returns>
    bool? GetPrepared();

    /// <summary>
    /// Builds the query for the given SQL dialect
    /// </summary>
    /// <param name="dialect">The SQL dialect to use</param>
    /// <param name="format">The layout of the text: on one line as it is run (the default), or one clause per line to read it</param>
    /// <returns>A tuple containing the query string and a dictionary of parameters</returns>
    (string query, Dictionary<string, object?> parameters) GetQuery(SqlDialectBase dialect, QueryFormat format = QueryFormat.Compact);
}
