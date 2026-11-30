using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Orm;
using Zenze.Queries;
using Zenze.Queries.Mapping;

namespace Zenze.Scaffolding.Templates;

/// <summary>
/// Template of the crudder of a table: the members that depend on the table, on top of the operations of <see cref="CrudderBase{TSelf, TTableMap, TEntity}"/>
/// </summary>
/// <template>Class name: the table name in PascalCase followed by Crudder.</template>
public sealed partial class TemplateCrudder : CrudderBase<TemplateCrudder, TemplateTableMap, Template>, ICrudder<TemplateCrudder, TemplateTableMap>
{
    /// <summary>
    /// Creates the crudder; private, so that the crudders are created only by the <see cref="CrudderFactory"/>, with its session, hooks and default schema
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the table, with its alias and schema</param>
    /// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
    private TemplateCrudder(QuerySession session, TemplateTableMap table, IReadOnlyList<ICrudderHook> hooks) : base(session, table, hooks)
    {
    }

    /// <inheritdoc />
    static TemplateCrudder ICrudder<TemplateCrudder>.Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks) => new(session, new TemplateTableMap(alias, schema), hooks);

    /// <inheritdoc />
    static TemplateCrudder ICrudder<TemplateCrudder, TemplateTableMap>.Create(QuerySession session, TemplateTableMap table, IReadOnlyList<ICrudderHook> hooks) => new(session, table, hooks);

    /// <inheritdoc />
    /// <template>Only for a table with an auto-increment column.</template>
    protected override IColumnMap? GeneratedKeyColumn => Table.Id;

    /// <summary>
    /// Reads the row with the given primary key
    /// </summary>
    /// <param name="id">The id</param>
    /// <param name="lockMode">The row lock to take until the end of the transaction (<c>FOR UPDATE</c> or <c>FOR SHARE</c>), or null for none; it needs a transaction</param>
    /// <param name="lockWait">What to do when the row is locked by another transaction, wait by default</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entity, or null if it does not exist or the joins of the crudder exclude it</returns>
    /// <template>One parameter for each primary key column, with its .NET type.</template>
    public Task<Template?> SelectByPrimaryKeyAsync(int id, LockMode? lockMode = null, LockWait lockWait = LockWait.Wait, CancellationToken cancellationToken = default) => SelectByKeyAsync([id], lockMode, lockWait, cancellationToken);

    /// <inheritdoc />
    /// <template>Only for a table with generated columns or columns with ON UPDATE.</template>
    protected override bool IsReadAfterUpdate => true;

    /// <inheritdoc />
    /// <template>One ordinal for each column, found by the name of its map column; one property for each column, read with the getter of its type
    /// (ENUM columns converted with the enumerations of the table); nullable columns check IsDBNull first; the entity read has no changed columns.</template>
    protected override Func<DbDataReader, Template> CreateRowReader(DbDataReader reader)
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
            Template entity = new() { Id = row.GetInt32(idOrdinal), Name = row.GetString(nameOrdinal), Notes = row.IsDBNull(notesOrdinal) ? null : row.GetString(notesOrdinal), CreatedAt = row.GetDateTime(createdAtOrdinal), Status = TemplateEnums.GetStatus(row.GetString(statusOrdinal)), UpdatedAt = row.GetDateTime(updatedAtOrdinal), NameLength = row.GetInt32(nameLengthOrdinal) };
            entity.ClearChangedColumns();
            return entity;
        };
    }

    /// <inheritdoc />
    /// <template>The primary key properties, in order.</template>
    protected override object?[] GetPrimaryKeyValues(Template entity) => [entity.Id];

    /// <inheritdoc />
    /// <template>Every column changed on the entity but the generated ones, ENUM columns converted to the values stored in the database,
    /// and cast to the enumeration type when the database needs it (PostgreSQL: SqlExpression.Cast(SqlExpression.Value(value), "type")).</template>
    protected override IReadOnlyList<(IColumnMap Column, object? Value)> GetInsertValues(Template entity)
    {
        List<(IColumnMap Column, object? Value)> values = [];
        if (entity.IsColumnChanged(0)) values.Add((Table.Id, entity.Id));
        if (entity.IsColumnChanged(1)) values.Add((Table.Name, entity.Name));
        if (entity.IsColumnChanged(2)) values.Add((Table.Notes, entity.Notes));
        if (entity.IsColumnChanged(3)) values.Add((Table.CreatedAt, entity.CreatedAt));
        if (entity.IsColumnChanged(4)) values.Add((Table.Status, TemplateEnums.GetDbValue(entity.Status)));
        if (entity.IsColumnChanged(5)) values.Add((Table.UpdatedAt, entity.UpdatedAt));
        return values;
    }

    /// <inheritdoc />
    /// <template>Every column changed on the entity but the primary key and the generated ones, ENUM columns converted to the values stored in the database.</template>
    protected override IReadOnlyList<(IColumnMap Column, object? Value)> GetUpdateValues(Template entity)
    {
        List<(IColumnMap Column, object? Value)> values = [];
        if (entity.IsColumnChanged(1)) values.Add((Table.Name, entity.Name));
        if (entity.IsColumnChanged(2)) values.Add((Table.Notes, entity.Notes));
        if (entity.IsColumnChanged(3)) values.Add((Table.CreatedAt, entity.CreatedAt));
        if (entity.IsColumnChanged(4)) values.Add((Table.Status, TemplateEnums.GetDbValue(entity.Status)));
        if (entity.IsColumnChanged(5)) values.Add((Table.UpdatedAt, entity.UpdatedAt));
        return values;
    }

    /// <inheritdoc />
    /// <template>Every column changed on the entity but the generated ones, with the original value kept by the entity and the current one.</template>
    protected override IReadOnlyList<ColumnChange> GetColumnChanges(Template entity)
    {
        List<ColumnChange> changes = [];
        if (entity.IsColumnChanged(0)) changes.Add(new ColumnChange(Table.Id, entity.GetOriginalValue(0), entity.Id));
        if (entity.IsColumnChanged(1)) changes.Add(new ColumnChange(Table.Name, entity.GetOriginalValue(1), entity.Name));
        if (entity.IsColumnChanged(2)) changes.Add(new ColumnChange(Table.Notes, entity.GetOriginalValue(2), entity.Notes));
        if (entity.IsColumnChanged(3)) changes.Add(new ColumnChange(Table.CreatedAt, entity.GetOriginalValue(3), entity.CreatedAt));
        if (entity.IsColumnChanged(4)) changes.Add(new ColumnChange(Table.Status, entity.GetOriginalValue(4), entity.Status));
        if (entity.IsColumnChanged(5)) changes.Add(new ColumnChange(Table.UpdatedAt, entity.GetOriginalValue(5), entity.UpdatedAt));
        return changes;
    }

    /// <inheritdoc />
    /// <template>Every column.</template>
    protected override void SetStoredValues(Template entity, Template stored)
    {
        entity.Id = stored.Id;
        entity.Name = stored.Name;
        entity.Notes = stored.Notes;
        entity.CreatedAt = stored.CreatedAt;
        entity.Status = stored.Status;
        entity.UpdatedAt = stored.UpdatedAt;
        entity.NameLength = stored.NameLength;
        entity.ClearChangedColumns();
    }

    /// <inheritdoc />
    protected override void ClearChangedColumns(Template entity) => entity.ClearChangedColumns();

    /// <inheritdoc />
    /// <template>Only for a table with an auto-increment column, converting to the type of its property.</template>
    protected override void SetGeneratedKey(Template entity, long value) => entity.Id = (int)value;
}
