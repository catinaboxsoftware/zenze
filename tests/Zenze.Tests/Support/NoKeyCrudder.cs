using System;
using System.Collections.Generic;
using System.Data.Common;
using Zenze.Orm;
using Zenze.Queries.Mapping;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents the crudder of the test table without a primary key, which the base class refuses when it is created
/// </summary>
public sealed class NoKeyCrudder : CrudderBase<NoKeyCrudder, NoKeyTableMap, FixtureEntity>, ICrudder<NoKeyCrudder, NoKeyTableMap>
{
    /// <summary>
    /// Creates the crudder; private, so that the crudders are created only by the <see cref="CrudderFactory"/>, with its session, hooks and default schema
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the table, with its alias and schema</param>
    /// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    private NoKeyCrudder(QuerySession session, NoKeyTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) : base(session, table, hooks, tableMapFactory)
    {
    }

    /// <inheritdoc />
    static NoKeyCrudder ICrudder<NoKeyCrudder>.Create(QuerySession session, string? alias, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<NoKeyTableMap>(alias), hooks, tableMapFactory);

    /// <inheritdoc />
    static NoKeyCrudder ICrudder<NoKeyCrudder>.Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<NoKeyTableMap>(alias, schema), hooks, tableMapFactory);

    /// <inheritdoc />
    static NoKeyCrudder ICrudder<NoKeyCrudder, NoKeyTableMap>.Create(QuerySession session, NoKeyTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, table, hooks, tableMapFactory);

    /// <inheritdoc />
    protected override Func<DbDataReader, FixtureEntity> CreateRowReader(DbDataReader reader) => row => new FixtureEntity { Name = row.GetString(0) };

    /// <inheritdoc />
    protected override object? GetColumnValue(FixtureEntity entity, ColumnMapBase column, bool useDbValue) => column.Name switch
    {
        "message" => entity.Name,
        _ => throw new ArgumentException("The mapped column does not belong to this entity", nameof(column))
    };
}
