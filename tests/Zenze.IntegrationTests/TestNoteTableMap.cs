using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.IntegrationTests;

/// <summary>
/// Represents the map of the test table of notes, children of the template table, shaped like a generated map
/// </summary>
public sealed class TestNoteTableMap : TableMapBase, ITableMap<TestNoteTableMap>
{
    /// <summary>
    /// Creates the map
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema, or null for none</param>
    public TestNoteTableMap(string? alias = null, string? schema = null) : base("template_note", alias, schema)
    {
        Id = new ColumnMap<int>(this, "id", isPrimaryKey: true);
        TemplateId = new ColumnMap<int>(this, "template_id");
        Active = new ColumnMap<bool>(this, "active");
    }

    /// <summary>
    /// Gets the id column
    /// </summary>
    public ColumnMap<int> Id { get; }

    /// <summary>
    /// Gets the template_id column
    /// </summary>
    public ColumnMap<int> TemplateId { get; }

    /// <summary>
    /// Gets the active column
    /// </summary>
    public ColumnMap<bool> Active { get; }

    /// <inheritdoc />
    public static TestNoteTableMap Create(string? alias, string? schema) => new(alias, schema);

    /// <inheritdoc />
    protected override IEnumerable<ColumnMapBase> BuildColumns() => [Id, TemplateId, Active];

    /// <inheritdoc />
    protected override IReadOnlyList<ColumnMapBase> BuildPrimaryKey() => [Id];
}
