namespace Zenze.Orm;

/// <summary>
/// Represents the write a crudder made on a row
/// </summary>
public enum CrudderAction
{
    /// <summary>
    /// Represents the insert of a row
    /// </summary>
    Insert,

    /// <summary>
    /// Represents the update of a row
    /// </summary>
    Update,

    /// <summary>
    /// Represents the delete of a row
    /// </summary>
    Delete,

    /// <summary>
    /// Represents the insert or update of a row by an upsert: the databases do not all say which of the two
    /// </summary>
    Upsert
}
