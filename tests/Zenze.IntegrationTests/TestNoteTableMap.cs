using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.IntegrationTests;

/// <summary>
/// Map of the test table of notes, children of the template table, shaped like a generated map
/// </summary>
public sealed class TestNoteTableMap : TableMapBase, ICreatableTableMap<TestNoteTableMap>
{
    /// <summary>
    /// Creates the map
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema, or null for none</param>
    public TestNoteTableMap(string? alias = null, string? schema = null) : base("template_note", alias, schema)
    {
        Id = new ColumnMap(this, "id", typeof(int));
        TemplateId = new ColumnMap(this, "template_id", typeof(int));
        Active = new ColumnMap(this, "active", typeof(bool));
    }

    /// <summary>
    /// The id column
    /// </summary>
    public ColumnMap Id { get; }

    /// <summary>
    /// The template_id column
    /// </summary>
    public ColumnMap TemplateId { get; }

    /// <summary>
    /// The active column
    /// </summary>
    public ColumnMap Active { get; }

    /// <inheritdoc />
    public static TestNoteTableMap Create(string? alias, string? schema) => new(alias, schema);

    /// <inheritdoc />
    protected override IEnumerable<IColumnMap> GetColumns() => [Id, TemplateId, Active];

    /// <inheritdoc />
    protected override IReadOnlyList<IColumnMap> GetPrimaryKey() => [Id];
}
