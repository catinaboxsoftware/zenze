using System;
using System.Collections.Generic;
using System.Data.Common;
using Zenze.Orm;
using Zenze.Queries;
using Zenze.Queries.Mapping;

namespace Zenze.Tests.Support;

/// <summary>
/// Crudder of the test table without a primary key, which the base class refuses when it is created
/// </summary>
public sealed class NoKeyCrudder : CrudderBase<NoKeyCrudder, NoKeyTableMap, string>, ICrudder<NoKeyCrudder, NoKeyTableMap>
{
    /// <summary>
    /// Creates the crudder; private, so that the crudders are created only by the <see cref="CrudderFactory"/>, with its session, hooks and default schema
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the table, with its alias and schema</param>
    /// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
    private NoKeyCrudder(QuerySession session, NoKeyTableMap table, IReadOnlyList<ICrudderHook> hooks) : base(session, table, hooks)
    {
    }

    /// <inheritdoc />
    static NoKeyCrudder ICrudder<NoKeyCrudder>.Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks) => new(session, new NoKeyTableMap(alias, schema), hooks);

    /// <inheritdoc />
    static NoKeyCrudder ICrudder<NoKeyCrudder, NoKeyTableMap>.Create(QuerySession session, NoKeyTableMap table, IReadOnlyList<ICrudderHook> hooks) => new(session, table, hooks);

    /// <inheritdoc />
    protected override Func<DbDataReader, string> CreateRowReader(DbDataReader reader) => row => row.GetString(0);

    /// <inheritdoc />
    protected override object?[] GetPrimaryKeyValues(string entity) => [];

    /// <inheritdoc />
    protected override IReadOnlyList<(IColumnMap Column, object? Value)> GetInsertValues(string entity) => [(Table.Message, entity)];

    /// <inheritdoc />
    protected override IReadOnlyList<(IColumnMap Column, object? Value)> GetUpdateValues(string entity) => [];

    /// <inheritdoc />
    protected override IReadOnlyList<ColumnChange> GetColumnChanges(string entity) => [];

    /// <inheritdoc />
    protected override void SetStoredValues(string entity, string stored)
    {
    }

    /// <inheritdoc />
    protected override void ClearChangedColumns(string entity)
    {
    }
}
