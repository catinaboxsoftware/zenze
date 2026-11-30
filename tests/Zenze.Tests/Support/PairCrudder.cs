using System;
using System.Collections.Generic;
using System.Data.Common;
using Zenze.Orm;
using Zenze.Queries;
using Zenze.Queries.Mapping;

namespace Zenze.Tests.Support;

/// <summary>
/// Crudder of the test table with a composite primary key, whose rows are read as pairs
/// </summary>
public sealed class PairCrudder : CrudderBase<PairCrudder, PairTableMap, Tuple<int, int>>, ICrudder<PairCrudder, PairTableMap>
{
    /// <summary>
    /// Creates the crudder; private, so that the crudders are created only by the <see cref="CrudderFactory"/>, with its session, hooks and default schema
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the table, with its alias and schema</param>
    /// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
    private PairCrudder(QuerySession session, PairTableMap table, IReadOnlyList<ICrudderHook> hooks) : base(session, table, hooks)
    {
    }

    /// <inheritdoc />
    static PairCrudder ICrudder<PairCrudder>.Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks) => new(session, new PairTableMap(alias, schema), hooks);

    /// <inheritdoc />
    static PairCrudder ICrudder<PairCrudder, PairTableMap>.Create(QuerySession session, PairTableMap table, IReadOnlyList<ICrudderHook> hooks) => new(session, table, hooks);

    /// <inheritdoc />
    protected override Func<DbDataReader, Tuple<int, int>> CreateRowReader(DbDataReader reader) => row => Tuple.Create(row.GetInt32(0), row.GetInt32(1));

    /// <inheritdoc />
    protected override object?[] GetPrimaryKeyValues(Tuple<int, int> entity) => [entity.Item1, entity.Item2];

    /// <inheritdoc />
    protected override IReadOnlyList<(IColumnMap Column, object? Value)> GetInsertValues(Tuple<int, int> entity) => [(Table.First, entity.Item1), (Table.Second, entity.Item2)];

    /// <inheritdoc />
    protected override IReadOnlyList<(IColumnMap Column, object? Value)> GetUpdateValues(Tuple<int, int> entity) => [];

    /// <inheritdoc />
    protected override IReadOnlyList<ColumnChange> GetColumnChanges(Tuple<int, int> entity) => [];

    /// <inheritdoc />
    protected override void SetStoredValues(Tuple<int, int> entity, Tuple<int, int> stored)
    {
    }

    /// <inheritdoc />
    protected override void ClearChangedColumns(Tuple<int, int> entity)
    {
    }
}
