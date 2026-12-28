namespace Zenze.Queries.Statements;

/// <summary>
/// Represents the layout of the SQL text returned by <see cref="IQuery.GetQuery"/>
/// </summary>
public enum QueryFormat
{
    /// <summary>
    /// Represents the whole query on one line, as it is run: the form for the logs, the comparisons and the tests
    /// </summary>
    Compact,

    /// <summary>
    /// Represents one clause per line and the subqueries indented, to read the query (e.g. in a debugger or in the documentation); the text means the same as the compact one
    /// </summary>
    Indented
}
