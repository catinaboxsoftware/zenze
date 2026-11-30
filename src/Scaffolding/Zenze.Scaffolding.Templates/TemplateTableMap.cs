using System;
using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.Scaffolding.Templates;

/// <summary>
/// Template of the map of a table, used to write queries: the table name and one mapped column for each column
/// </summary>
/// <template>Class name: the table name in PascalCase followed by TableMap.</template>
public sealed class TemplateTableMap : TableMapBase, ICreatableTableMap<TemplateTableMap>
{
    /// <summary>
    /// Creates the map, with an optional alias and schema; use more instances with different aliases to use the table more times in a query
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema of the table (on MySQL and MariaDB, its database), or null for the default one of the connection</param>
    /// <template>The table name, as in the database.</template>
    public TemplateTableMap(string? alias = null, string? schema = null) : base("template", alias, schema)
    {
        Id = new ColumnMap<int>(this, "id");
        Name = new ColumnMap<string>(this, "name");
        Notes = new ColumnMap<string?>(this, "notes");
        CreatedAt = new ColumnMap<DateTime>(this, "created_at");
        Status = new ColumnMap<TemplateEnums.Status>(this, "status", TemplateEnums.GetDbValue);
        UpdatedAt = new ColumnMap<DateTime>(this, "updated_at");
        NameLength = new ColumnMap<int>(this, "name_length");
    }

    /// <summary>
    /// The id column
    /// </summary>
    /// <template>One property for each column, named like the entity property and created in the constructor with the column name and the .NET type.</template>
    public ColumnMap<int> Id { get; }

    /// <summary>
    /// The name column
    /// </summary>
    public ColumnMap<string> Name { get; }

    /// <summary>
    /// The notes column
    /// </summary>
    public ColumnMap<string?> Notes { get; }

    /// <summary>
    /// The created_at column
    /// </summary>
    public ColumnMap<DateTime> CreatedAt { get; }

    /// <summary>
    /// The status column
    /// </summary>
    public ColumnMap<TemplateEnums.Status> Status { get; }

    /// <summary>
    /// The updated_at column
    /// </summary>
    public ColumnMap<DateTime> UpdatedAt { get; }

    /// <summary>
    /// The name_length column
    /// </summary>
    public ColumnMap<int> NameLength { get; }

    /// <inheritdoc />
    public static TemplateTableMap Create(string? alias, string? schema) => new(alias, schema);

    /// <inheritdoc />
    /// <template>Every column, in the table order.</template>
    protected override IEnumerable<IColumnMap> GetColumns() => [Id, Name, Notes, CreatedAt, Status, UpdatedAt, NameLength];

    /// <inheritdoc />
    /// <template>The primary key columns, in order.</template>
    protected override IReadOnlyList<IColumnMap> GetPrimaryKey() => [Id];
}
