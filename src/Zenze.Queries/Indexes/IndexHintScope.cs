namespace Zenze.Queries.Indexes;

/// <summary>
/// Represents the part of the query an index hint clause applies to
/// </summary>
public enum IndexHintScope
{
    /// <summary>
    /// The whole query: row lookup, joins, sorting and grouping (MySQL: no FOR clause)
    /// </summary>
    All,
    /// <summary>
    /// Row lookup and joins (MySQL: FOR JOIN)
    /// </summary>
    Join,
    /// <summary>
    /// Sorting (MySQL: FOR ORDER BY)
    /// </summary>
    OrderBy,
    /// <summary>
    /// Grouping (MySQL: FOR GROUP BY)
    /// </summary>
    GroupBy
}
