#pragma warning disable IDE0005
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Orm;
using Zenze.Queries.Mapping;
using Zenze.Queries.Sessions;

namespace Zenze.Scaffolding.Templates;

/// <summary>
/// Represents the common structure of a generated crudder
/// </summary>
internal sealed partial class TemplateCrudder : CrudderBase<TemplateCrudder, TemplateTableMap, Template>, ICrudder<TemplateCrudder, TemplateTableMap>
{
    /// <summary>
    /// Creates the crudder on its session, table map and hooks
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the table</param>
    /// <param name="hooks">The write hooks</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    private TemplateCrudder(QuerySession session, TemplateTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) : base(session, table, hooks, tableMapFactory)
    {
    }

    /// <inheritdoc />
    static TemplateCrudder ICrudder<TemplateCrudder>.Create(QuerySession session, string? alias, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<TemplateTableMap>(alias), hooks, tableMapFactory);

    /// <inheritdoc />
    static TemplateCrudder ICrudder<TemplateCrudder>.Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<TemplateTableMap>(alias, schema), hooks, tableMapFactory);

    /// <inheritdoc />
    static TemplateCrudder ICrudder<TemplateCrudder, TemplateTableMap>.Create(QuerySession session, TemplateTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, table, hooks, tableMapFactory);

    #region SchemaMembers

    /// <inheritdoc />
    protected override Func<DbDataReader, Template> CreateRowReader(DbDataReader reader)
    {
        int ordinal = reader.GetOrdinal(Table.Id.Name);
        return row =>
        {
            Template entity = new() { Id = row.GetInt32(ordinal) };
            entity.ClearChangedColumns();
            return entity;
        };
    }

    /// <inheritdoc />
    protected override object? GetColumnValue(Template entity, ColumnMapBase column, bool useDbValue) => column.Name switch
    {
        "id" => entity.Id,
        _ => throw new ArgumentException("The mapped column does not belong to this entity", nameof(column))
    };

    #endregion

}
