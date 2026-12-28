using System;
using System.Collections.Generic;
using System.Data.Common;
using Zenze.Orm;
using Zenze.Queries.Mapping;
using Zenze.Queries.Sessions;

namespace Zenze.Tests.Support;

/// <summary>
/// Represents the crudder of the test table with a composite primary key, whose rows are read as pairs
/// </summary>
public sealed class PairCrudder : CrudderBase<PairCrudder, PairTableMap, PairEntity>, ICrudder<PairCrudder, PairTableMap>
{
    /// <summary>
    /// Creates the crudder; private, so that the crudders are created only by the <see cref="CrudderFactory"/>, with its session, hooks and default schema
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the table, with its alias and schema</param>
    /// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    private PairCrudder(QuerySession session, PairTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) : base(session, table, hooks, tableMapFactory)
    {
    }

    /// <inheritdoc />
    static PairCrudder ICrudder<PairCrudder>.Create(QuerySession session, string? alias, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<PairTableMap>(alias), hooks, tableMapFactory);

    /// <inheritdoc />
    static PairCrudder ICrudder<PairCrudder>.Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<PairTableMap>(alias, schema), hooks, tableMapFactory);

    /// <inheritdoc />
    static PairCrudder ICrudder<PairCrudder, PairTableMap>.Create(QuerySession session, PairTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, table, hooks, tableMapFactory);

    /// <inheritdoc />
    protected override Func<DbDataReader, PairEntity> CreateRowReader(DbDataReader reader) => row => new PairEntity { First = row.GetInt32(0), Second = row.GetInt32(1) };

    /// <inheritdoc />
    protected override object? GetColumnValue(PairEntity entity, ColumnMapBase column, bool useDbValue) => column.Name switch
    {
        "first" => entity.First,
        "second" => entity.Second,
        _ => throw new ArgumentException("The mapped column does not belong to this entity", nameof(column))
    };
}
