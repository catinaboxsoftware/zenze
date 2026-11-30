namespace Zenze.Scaffolding.Generation;

/// <summary>
/// What the scaffold generates for each table
/// </summary>
public enum ScaffoldMode
{
    /// <summary>
    /// Everything the ORM needs: entities, table maps, crudders and the enumerations of the ENUM columns
    /// </summary>
    Orm,

    /// <summary>
    /// Only what the query builder needs: the table maps and the enumerations of the ENUM columns, which depend on Zenze.Queries alone
    /// </summary>
    Query
}
