using System;

namespace Zenze.Orm;

/// <summary>
/// What a crudder needs to know of the change tracking of an entity, besides its columns
/// </summary>
internal interface IEntityState
{
    /// <summary>
    /// Gets whether the entity was read from the database or written to it, so that its key is the one of a row also when nothing is marked as changed
    /// </summary>
    bool IsStored { get; }

    /// <summary>
    /// Saves the values and the change tracking of the entity, to put them back when the transaction of a write is rolled back
    /// </summary>
    /// <returns>The action that puts them back</returns>
    Action CreateRestore();
}
