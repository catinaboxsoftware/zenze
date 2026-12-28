using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Orm;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Sessions;

namespace Zenze.TestFixtures;

/// <summary>
/// Provides a sample crudder: the members that depend on the table, on top of the operations of <see cref="CrudderBase{TSelf, TTableMap, TEntity}"/>
/// </summary>
public sealed partial class FixtureCrudder : CrudderBase<FixtureCrudder, FixtureTableMap, FixtureEntity>, ICrudder<FixtureCrudder, FixtureTableMap>
{
    /// <summary>
    /// Creates the crudder; private, so that the crudders are created only by the <see cref="CrudderFactory"/>, with its session, hooks and default schema
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the table, with its alias and schema</param>
    /// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
    /// <param name="tableMapFactory">The shared table map factory</param>
    private FixtureCrudder(QuerySession session, FixtureTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) : base(session, table, hooks, tableMapFactory)
    {
    }

    /// <inheritdoc />
    static FixtureCrudder ICrudder<FixtureCrudder>.Create(QuerySession session, string? alias, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<FixtureTableMap>(alias), hooks, tableMapFactory);

    /// <inheritdoc />
    static FixtureCrudder ICrudder<FixtureCrudder>.Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, tableMapFactory.Create<FixtureTableMap>(alias, schema), hooks, tableMapFactory);

    /// <inheritdoc />
    static FixtureCrudder ICrudder<FixtureCrudder, FixtureTableMap>.Create(QuerySession session, FixtureTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) => new(session, table, hooks, tableMapFactory);

    /// <summary>
    /// Reads the row with the given primary key
    /// </summary>
    /// <param name="id">The id</param>
    /// <param name="lockMode">The row lock to take until the end of the transaction (<c>FOR UPDATE</c> or <c>FOR SHARE</c>), or null for none; it needs a transaction</param>
    /// <param name="lockWait">What to do when the row is locked by another transaction, wait by default</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entity, or null if it does not exist or the joins of the crudder exclude it</returns>
    public Task<FixtureEntity?> SelectByPrimaryKeyAsync(int id, LockMode? lockMode = null, LockWait lockWait = LockWait.Wait, CancellationToken cancellationToken = default) => SelectByKeyAsync([id], lockMode, lockWait, cancellationToken);

    /// <inheritdoc />
    protected override Func<DbDataReader, FixtureEntity> CreateRowReader(DbDataReader reader)
    {
        int idOrdinal = reader.GetOrdinal(Table.Id.Name);
        int nameOrdinal = reader.GetOrdinal(Table.Name.Name);
        int notesOrdinal = reader.GetOrdinal(Table.Notes.Name);
        int createdAtOrdinal = reader.GetOrdinal(Table.CreatedAt.Name);
        int statusOrdinal = reader.GetOrdinal(Table.Status.Name);
        int updatedAtOrdinal = reader.GetOrdinal(Table.UpdatedAt.Name);
        int nameLengthOrdinal = reader.GetOrdinal(Table.NameLength.Name);
        return row =>
        {
            FixtureEntity entity = new() { Id = row.GetInt32(idOrdinal), Name = row.GetString(nameOrdinal), Notes = row.IsDBNull(notesOrdinal) ? null : row.GetString(notesOrdinal), CreatedAt = row.GetDateTime(createdAtOrdinal), Status = FixtureEnums.GetStatus(row.GetString(statusOrdinal)), UpdatedAt = row.GetDateTime(updatedAtOrdinal), NameLength = row.GetInt32(nameLengthOrdinal) };
            entity.ClearChangedColumns();
            return entity;
        };
    }

    /// <inheritdoc />
    protected override object? GetColumnValue(FixtureEntity entity, ColumnMapBase column, bool useDbValue) => column.Name switch
    {
        "id" => entity.Id,
        "name" => entity.Name,
        "notes" => entity.Notes,
        "created_at" => entity.CreatedAt,
        "status" => useDbValue ? Table.Status.GetDbValue(entity.Status) : entity.Status,
        "updated_at" => entity.UpdatedAt,
        "name_length" => entity.NameLength,
        _ => throw new ArgumentException("The mapped column does not belong to this entity", nameof(column))
    };

    /// <inheritdoc />
    protected override void SetGeneratedKey(FixtureEntity entity, long value) => entity.Id = (int)value;
}
