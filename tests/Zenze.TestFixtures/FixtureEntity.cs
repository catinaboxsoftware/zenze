using System;
using System.Collections.Generic;
using Zenze.Orm;

namespace Zenze.TestFixtures;

/// <summary>
/// Provides a sample entity: one property for each column, and a tracker of the columns set since the entity was created, read or written,
/// so that inserts write only the columns set (the others take the default of the database) and updates only the columns changed.
/// This fixture is shared by unit and integration tests and is never read by the scaffolder.
/// </summary>
public sealed partial class FixtureEntity : EntityBase<FixtureEntity>
{
    /// <summary>
    /// Maps fixture column names to entity-owned tracking positions
    /// </summary>
    private static readonly Dictionary<string, int> COLUMN_ORDINALS = new(StringComparer.Ordinal)
    {
        ["id"] = 0,
        ["name"] = 1,
        ["notes"] = 2,
        ["created_at"] = 3,
        ["status"] = 4,
        ["updated_at"] = 5,
        ["name_length"] = 6
    };

    /// <summary>
    /// Creates the fixture entity with its table and column metadata
    /// </summary>
    public FixtureEntity() : base("template", COLUMN_ORDINALS)
    {
    }

    /// <summary>
    /// Gets or sets the auto-increment primary key
    /// </summary>
    public int Id { get => field; set => SetColumn(ref field, value, 0); }

    /// <summary>
    /// Gets or sets the required text
    /// </summary>
    public string Name { get => field; set => SetColumn(ref field, value, 1); } = string.Empty;

    /// <summary>
    /// Gets or sets the optional text
    /// </summary>
    public string? Notes { get => field; set => SetColumn(ref field, value, 2); }

    /// <summary>
    /// Gets or sets the date and time of creation
    /// </summary>
    public DateTime CreatedAt { get => field; set => SetColumn(ref field, value, 3); }

    /// <summary>
    /// Gets or sets the publication status
    /// </summary>
    public FixtureEnums.Status Status { get => field; set => SetColumn(ref field, value, 4); }

    /// <summary>
    /// Gets or sets the date and time of the last change, set by the database
    /// </summary>
    public DateTime UpdatedAt { get => field; set => SetColumn(ref field, value, 5); }

    /// <summary>
    /// Gets or sets the length of the name, computed by the database
    /// </summary>
    public int NameLength { get; internal set; }

    /// <summary>
    /// Copies mapped column values through the destination setters and includes primary keys only when requested
    /// </summary>
    /// <param name="entity">The destination entity, whose writable columns are marked as changed</param>
    /// <param name="includePrimaryKey">Whether to copy the primary key</param>
    /// <remarks>Reference values are shared; persistence state and original values are not copied</remarks>
    public override void CopyTo(FixtureEntity entity, bool includePrimaryKey = false)
    {
        if (includePrimaryKey) entity.Id = Id;
        entity.Name = Name;
        entity.Notes = Notes;
        entity.CreatedAt = CreatedAt;
        entity.Status = Status;
        entity.UpdatedAt = UpdatedAt;
        entity.NameLength = NameLength;
    }
}
