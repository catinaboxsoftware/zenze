namespace Zenze.Providers.MySql.Indexes;

/// <summary>
/// Represents the type of an index hint clause
/// </summary>
public enum IndexHintType
{
    /// <summary>
    /// Suggests the indexes to use (MySQL: USE INDEX)
    /// </summary>
    Use,

    /// <summary>
    /// Forces the use of the indexes, a table scan is used only if they cannot be (MySQL: FORCE INDEX)
    /// </summary>
    Force,

    /// <summary>
    /// Excludes the indexes (MySQL: IGNORE INDEX)
    /// </summary>
    Ignore
}
