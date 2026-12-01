using System;
using System.Collections.Generic;
using Zenze.Orm;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents a test row with a composite primary key
/// </summary>
public sealed class PairEntity : EntityBase<PairEntity>
{
    /// <summary>
    /// Maps the composite key columns to their entity-owned positions
    /// </summary>
    private static readonly Dictionary<string, int> COLUMN_ORDINALS = new(StringComparer.Ordinal) { ["first"] = 0, ["second"] = 1 };

    /// <summary>
    /// Creates the entity with its table and column metadata
    /// </summary>
    public PairEntity() : base("pair", COLUMN_ORDINALS)
    {
    }

    /// <summary>
    /// Gets or sets the first key component
    /// </summary>
    public int First { get => field; set => SetColumn(ref field, value, 0); }

    /// <summary>
    /// Gets or sets the second key component
    /// </summary>
    public int Second { get => field; set => SetColumn(ref field, value, 1); }

    /// <inheritdoc />
    public override void CopyTo(PairEntity entity, bool includePrimaryKey = false)
    {
        if (includePrimaryKey)
        {
            entity.First = First;
            entity.Second = Second;
        }
    }
}
