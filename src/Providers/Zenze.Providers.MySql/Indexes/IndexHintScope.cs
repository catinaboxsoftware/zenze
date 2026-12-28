namespace Zenze.Providers.MySql.Indexes;

/// <summary>
/// Represents the part of the query an index hint clause applies to
/// </summary>
public enum IndexHintScope
{
    /// <summary>
    /// Represents the whole query: row lookup, joins, sorting and grouping (MySQL: no FOR clause)
    /// </summary>
    All,

    /// <summary>
    /// Represents row lookup and joins (MySQL: FOR JOIN)
    /// </summary>
    Join,

    /// <summary>
    /// Represents sorting (MySQL: FOR ORDER BY)
    /// </summary>
    OrderBy,

    /// <summary>
    /// Represents grouping (MySQL: FOR GROUP BY)
    /// </summary>
    GroupBy
}
