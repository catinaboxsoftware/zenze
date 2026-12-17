namespace Zenze.Orm;

/// <summary>
/// The write a crudder made on a row
/// </summary>
public enum CrudderAction
{
    /// <summary>
    /// The row was inserted
    /// </summary>
    Insert,

    /// <summary>
    /// The row was updated
    /// </summary>
    Update,

    /// <summary>
    /// The row was deleted
    /// </summary>
    Delete,

    /// <summary>
    /// The row was inserted or updated by an upsert: the databases do not all say which of the two
    /// </summary>
    Upsert
}
