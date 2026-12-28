#pragma warning disable IDE0005
using System;
using System.Collections.Generic;
using System.Data.Common;
using Zenze.Orm;
using Zenze.Queries.Mapping;
using Zenze.Queries.Sessions;

namespace Zenze.Scaffolding.Templates;

/// <summary>
/// Represents the common structure of the generated reader of a view
/// </summary>
internal sealed partial class TemplateReader : ReaderBase<TemplateReader, TemplateTableMap, TemplateRow>, ICrudder<TemplateReader, TemplateTableMap>
{
    /// <summary>
    /// Creates the reader on its session and map
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the view</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    private TemplateReader(QuerySession session, TemplateTableMap table, TableMapFactory tableMapFactory) : base(session, table, tableMapFactory)
    {
    }

    /// <inheritdoc />
    static TemplateReader ICrudder<TemplateReader>.Create(QuerySession session, string? alias, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<TemplateTableMap>(alias), tableMapFactory);

    /// <inheritdoc />
    static TemplateReader ICrudder<TemplateReader>.Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<TemplateTableMap>(alias, schema), tableMapFactory);

    /// <inheritdoc />
    static TemplateReader ICrudder<TemplateReader, TemplateTableMap>.Create(QuerySession session, TemplateTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, table, tableMapFactory);

    #region SchemaMembers

    /// <inheritdoc />
    protected override Func<DbDataReader, TemplateRow> CreateRowReader(DbDataReader reader)
    {
        int ordinal = reader.GetOrdinal(Table.Id.Name);
        return row => new TemplateRow { Id = row.GetInt32(ordinal) };
    }

    #endregion
}
