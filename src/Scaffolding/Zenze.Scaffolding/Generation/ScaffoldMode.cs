namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Tells what the scaffold generates for each table
/// </summary>
public enum ScaffoldMode
{
    /// <summary>
    /// Generates everything the ORM needs: entities, table maps, crudders and the enumerations of the ENUM columns
    /// </summary>
    Orm,

    /// <summary>
    /// Generates only what the query builder needs: the table maps and the enumerations of the ENUM columns, which depend on Zenze.Queries alone
    /// </summary>
    Query
}
