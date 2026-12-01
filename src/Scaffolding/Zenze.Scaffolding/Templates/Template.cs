using System;
using System.Collections.Generic;
using Zenze.Orm;

namespace Zenze.Scaffolding.Templates;

/// <summary>
/// Represents the schema-specific structure of a generated entity
/// </summary>
internal sealed partial class Template : EntityBase<Template>
{
    #region SchemaMembers

    /// <summary>
    /// Maps the example column to its entity-owned tracking position
    /// </summary>
    private static readonly Dictionary<string, int> COLUMN_ORDINALS = new(StringComparer.Ordinal) { ["id"] = 0 };

    /// <summary>
    /// Creates the example entity and supplies its physical table and column metadata
    /// </summary>
    public Template() : base("template", COLUMN_ORDINALS)
    {
    }

    /// <summary>
    /// Gets or sets the example primary key
    /// </summary>
    public int Id { get => field; set => SetColumn(ref field, value, 0); }

    /// <inheritdoc />
    public override void CopyTo(Template entity, bool includePrimaryKey = false)
    {
        if (includePrimaryKey)
        {
            entity.Id = Id;
        }
    }

    #endregion
}
