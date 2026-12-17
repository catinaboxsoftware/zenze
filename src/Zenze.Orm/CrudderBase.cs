using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;
using Zenze.Orm.Joins;
using Zenze.Queries;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;

namespace Zenze.Orm;

/// <summary>
/// Base class of the generated crudders: reads and changes the rows of one table through a database session.
/// The derived class, generated from the table, declares how to read a row, the values of the columns and, for an auto-increment key, how to set it.
/// Every query is tagged with the crudder and the method that ran it (e.g. <c>/* UsersCrudder.SelectWhereAsync */</c>), so a DBA can find it in the logs.
/// A crudder is meant to be created for one use (see <see cref="CrudderFactory"/>) and then dropped: it has its own map of the table and keeps the joins
/// added with <see cref="JoinTableMap(ITableMap, IColumnMap, IColumnMap, JoinType)"/>, used by every following read built by the crudder
/// (not by the queries passed to <see cref="SelectQueryAsync"/>, written by the caller), so it must not be shared.
/// </summary>
/// <typeparam name="TSelf">The crudder itself, so that the methods that add joins return it with its generated members</typeparam>
/// <typeparam name="TTableMap">The map of the table</typeparam>
/// <typeparam name="TEntity">The entity of the table</typeparam>
/// <param name="session">The database session, with the dialect that builds the queries</param>
/// <param name="table">The map of the table, with its alias and schema</param>
/// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
/// <param name="tableMapFactory">The shared factory for related table maps and schema resolution</param>
/// <exception cref="ArgumentNullException">Thrown when the map is null</exception>
/// <exception cref="ArgumentException">Thrown when the table has no primary key, which the crudder needs to read and write the rows</exception>
public abstract class CrudderBase<TSelf, TTableMap, TEntity>(QuerySession session, TTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory)
    where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
    where TTableMap : ITableMap<TTableMap>
    where TEntity : class, IEntity<TEntity>
{
    /// <summary>
    /// The joined tables, in the order they were added
    /// </summary>
    private readonly List<RelatedTable> _joins = [];


    /// <summary>
    /// The number of entities whose INSERTs <see cref="InsertManyAsync"/> sends in one batch
    /// </summary>
    private const int INSERT_BATCH_SIZE = 500;

    /// <summary>
    /// Gets the database session
    /// </summary>
    protected QuerySession Session { get; } = session;

    /// <summary>
    /// Gets the shared factory for maps created by relationship reads
    /// </summary>
    protected TableMapFactory TableMapFactory { get; } = tableMapFactory;

    /// <summary>
    /// Gets the map of the table, to build the conditions of <see cref="SelectWhereAsync"/>, <see cref="CountWhereAsync"/> and <see cref="DeleteWhereAsync(PredicateCollection, CancellationToken)"/>
    /// </summary>
    public TTableMap Table { get; } = table is null ? throw new ArgumentNullException(nameof(table)) : table.PrimaryKey.Count == 0 ? throw new ArgumentException($"The table {table.Name} has no primary key, which the crudder needs to read and write the rows", nameof(table)) : table;

    /// <summary>
    /// Gets or sets whether the queries are tagged with the crudder and the method that ran them
    /// </summary>
    public bool TagQueries { get; set; } = true;

    private bool? _prepared;

    /// <summary>
    /// Gets whether the crudder prepares its commands on the server: true or false by its choice, null when it leaves the choice to the session (<see cref="QuerySession.PrepareCommands"/>)
    /// </summary>
    /// <returns>The choice of the crudder, or null</returns>
    public bool? GetPrepared() => _prepared;

    /// <summary>
    /// Sets whether the crudder prepares its commands on the server, for every query it builds from now on, its own batches included (e.g. the insert with the reading back of the row).
    /// A query passed by the caller (<see cref="SelectQueryAsync"/>) keeps its own choice when it has one; the writer of <see cref="BulkWriteAsync"/> builds its own commands, and a <see cref="CrudderBatch"/> is one command for more crudders, so both follow the session.
    /// </summary>
    /// <param name="prepared">True to prepare, false not to, null to leave the choice to the session again</param>
    /// <returns>The crudder</returns>
    public TSelf SetPrepared(bool? prepared)
    {
        _prepared = prepared;
        return (TSelf)this;
    }

    /// <summary>
    /// Gets the hooks run after every write on the row of an entity, in order and in the same transaction (see <see cref="ICrudderHook"/>), given by the factory that created the crudder
    /// </summary>
    public IReadOnlyList<ICrudderHook> Hooks { get; } = hooks;

    /// <summary>
    /// Gets the auto-increment key column, whose value is generated by the database on insert, or null if the table has none
    /// </summary>
    private IColumnMap? GeneratedKeyColumn => Table.Columns.SingleOrDefault(column => column.IsAutoIncrement);

    /// <summary>
    /// Creates the function that reads the rows of a result as entities. It is called once, on the first row, and finds the ordinals of the columns by name:
    /// the rows are then read by ordinal with the typed getters, so they cost no lookup each, and a column is never read in place of another whatever its position in the query
    /// </summary>
    /// <param name="reader">The reader of the result, positioned on the first row</param>
    /// <returns>The function that reads the current row</returns>
    protected internal abstract Func<DbDataReader, TEntity> CreateRowReader(DbDataReader reader);

    /// <summary>
    /// Gets one concrete entity value, converting it for SQL only when requested
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="column">The mapped column</param>
    /// <param name="useDbValue">Whether to apply the column's typed database conversion</param>
    /// <returns>The column value</returns>
    protected abstract object? GetColumnValue(TEntity entity, IColumnMap column, bool useDbValue);

    /// <summary>
    /// Gets whether the database can supply values during insertion
    /// </summary>
    private bool IsReadAfterInsert => Table.HasTriggers || Table.Columns.Any(column => column.IsSetOnInsert);

    /// <summary>
    /// Gets whether the database can change values during an update
    /// </summary>
    private bool IsReadAfterUpdate => Table.HasTriggers || Table.Columns.Any(column => column.IsUpdatedOnUpdate);

    /// <summary>
    /// Reads a GUID stored as text (e.g. a MySQL <c>char(36)</c>) for the generated code, whether the driver returns it as a <see cref="Guid"/> or as text
    /// </summary>
    /// <param name="reader">The reader, on the row</param>
    /// <param name="ordinal">The ordinal of the column</param>
    /// <returns>The GUID</returns>
    /// <exception cref="InvalidCastException">Thrown when the value is neither a GUID nor text</exception>
    protected static Guid GetTextGuid(DbDataReader reader, int ordinal) => reader.GetValue(ordinal) switch
    {
        Guid guid => guid,
        string text => Guid.Parse(text),
        object value => throw new InvalidCastException($"A value of type {value.GetType().Name} is not a GUID")
    };

    /// <summary>
    /// Reads as text a column that stores GUIDs as text (e.g. a MySQL <c>char(36)</c> read as string) for the generated code, also when the driver returns it as a <see cref="Guid"/>
    /// </summary>
    /// <param name="reader">The reader, on the row</param>
    /// <param name="ordinal">The ordinal of the column</param>
    /// <returns>The text</returns>
    protected static string GetGuidText(DbDataReader reader, int ordinal) => reader.GetValue(ordinal) is Guid guid ? guid.ToString() : reader.GetString(ordinal);

    /// <summary>
    /// Sets on an entity the key generated by the database for it on insert; called only when <see cref="GeneratedKeyColumn"/> is set
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="value">The generated key</param>
    protected virtual void SetGeneratedKey(TEntity entity, long value)
    {
    }

    /// <summary>
    /// Adds a join to the reads and counts built by the crudder from now on (e.g. <c>INNER JOIN sessions AS s ON s.user_id = u.id</c>):
    /// the conditions of the reads may use the columns of the joined table, and only the columns of the crudder table are read.
    /// A join towards children (e.g. users joined to their sessions) returns an entity for each related row: use the Distinct methods to read each entity once.
    /// </summary>
    /// <param name="table">The joined table, with a name or alias not used yet by the crudder</param>
    /// <param name="column">The column of the crudder table or of a table joined before</param>
    /// <param name="relatedColumn">The column of the joined table</param>
    /// <param name="joinType">The type of join, INNER by default</param>
    /// <returns>The crudder</returns>
    /// <exception cref="ArgumentException">Thrown when the name of the table is already used, or a column belongs to another table</exception>
    public TSelf JoinTableMap(ITableMap table, IColumnMap column, IColumnMap relatedColumn, JoinType joinType = JoinType.Inner) => JoinTableMap(table, [(column, relatedColumn)], joinType);

    /// <summary>
    /// Adds a join on more pairs of columns (a composite key), as <see cref="JoinTableMap(ITableMap, IColumnMap, IColumnMap, JoinType)"/>
    /// </summary>
    /// <param name="table">The joined table, with a name or alias not used yet by the crudder</param>
    /// <param name="columns">The pairs of joined columns, at least one: the column of the crudder table or of a table joined before, and the column of the joined table</param>
    /// <param name="joinType">The type of join, INNER by default</param>
    /// <returns>The crudder</returns>
    /// <exception cref="ArgumentException">Thrown when there are no columns, the name of the table is already used, or a column belongs to another table</exception>
    public TSelf JoinTableMap(ITableMap table, IReadOnlyList<(IColumnMap Column, IColumnMap RelatedColumn)> columns, JoinType joinType = JoinType.Inner)
    {
        if (columns.Count == 0) throw new ArgumentException("At least one pair of columns is required", nameof(columns));
        PredicateCollection on = new();
        foreach ((IColumnMap column, IColumnMap relatedColumn) in columns)
        {
            if (!ReferenceEquals(relatedColumn.OwningTable, table)) throw new ArgumentException($"The column {relatedColumn.Name} does not belong to the joined table", nameof(columns));
            if (!ReferenceEquals(column.OwningTable, Table) && !_joins.Any(join => ReferenceEquals(join.Table, column.OwningTable))) throw new ArgumentException($"The column {column.Name} belongs neither to the table of the crudder nor to a table joined before", nameof(columns));
            on.AddRelation(relatedColumn, column);
        }
        return JoinTableMap(table, on, joinType);
    }

    /// <summary>
    /// Adds a join on a condition written by the caller (e.g. on a range of dates), as <see cref="JoinTableMap(ITableMap, IColumnMap, IColumnMap, JoinType)"/>
    /// </summary>
    /// <param name="table">The joined table, with a name or alias not used yet by the crudder</param>
    /// <param name="on">The join condition, at least one, on the joined table, the crudder table and the tables joined before; it is kept, not copied, so later changes to it change the reads</param>
    /// <param name="joinType">The type of join, INNER by default; not CROSS, which has no condition</param>
    /// <returns>The crudder</returns>
    /// <exception cref="ArgumentException">Thrown when the condition is empty, the join is CROSS, or the name of the table is already used</exception>
    public TSelf JoinTableMap(ITableMap table, PredicateCollection on, JoinType joinType = JoinType.Inner)
    {
        if (on.Count == 0) throw new ArgumentException("The join condition is empty", nameof(on));
        if (joinType == JoinType.Cross) throw new ArgumentException("A CROSS JOIN has no condition", nameof(joinType));

        //confronto gli alias, o i nomi qualificati delle tabelle senza alias, perché due mappe diverse della stessa tabella senza alias darebbero un nome non univoco
        string name = table.ReferenceName;
        if (String.Equals(Table.ReferenceName, name, StringComparison.OrdinalIgnoreCase) || _joins.Any(join => String.Equals(join.Table.ReferenceName, name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"The name {name} is already used in the query of the crudder: create the map with another alias", nameof(table));
        _joins.Add(new RelatedTable(table, joinType, on));
        return (TSelf)this;
    }

    /// <summary>
    /// Gets whether at least one row matches the conditions: <c>SELECT</c> of the first key column with <c>LIMIT 1</c>, without reading the entity
    /// </summary>
    /// <param name="where">The conditions, on the columns of the table map and of the joined tables</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>True if a row matches</returns>
    public Task<bool> ExistsWhereAsync(PredicateCollection where, CancellationToken cancellationToken = default) => ExistsRowsAsync(where, cancellationToken);

    /// <summary>
    /// Gets whether the table has at least one row (with the joins of the crudder, at least one row they keep), as <see cref="ExistsWhereAsync"/> does without conditions
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>True if the table has a row</returns>
    public Task<bool> ExistsAsync(CancellationToken cancellationToken = default) => ExistsRowsAsync(new PredicateCollection(), cancellationToken);

    /// <summary>
    /// Reads the first key column of the first row matching the conditions, for <see cref="ExistsAsync"/> and <see cref="ExistsWhereAsync"/>
    /// </summary>
    /// <param name="where">The conditions</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tag</param>
    /// <returns>True if a row matches</returns>
    private async Task<bool> ExistsRowsAsync(PredicateCollection where, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        SelectQuery existsQuery = CreateJoinedSelect(where).Select(Table.PrimaryKey[0]).Limit(1);
        return (await Session.GetRowsAsync(AddCallerTag(existsQuery, caller), reader => 1, cancellationToken)).Count > 0;
    }

    /// <summary>
    /// Reads all the rows of the table, with the mapped columns, ordered by primary key (or by the columns of <c>orderBy</c>, then the primary key), optionally a page of them
    /// </summary>
    /// <param name="limit">The maximum number of rows, or null for all</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last order so that the pages are stable; null to order by primary key only</param>
    /// <param name="lockMode">The row lock to take until the end of the transaction (<c>FOR UPDATE</c> or <c>FOR SHARE</c>), or null for none; it needs a transaction</param>
    /// <param name="lockWait">What to do when the rows are locked by another transaction, wait by default</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities</returns>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="lockMode"/> is set outside a transaction</exception>
    public Task<List<TEntity>> SelectAllAsync(long? limit = null, long? offset = null, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, LockMode? lockMode = null, LockWait lockWait = LockWait.Wait, CancellationToken cancellationToken = default) => SelectRowsAsync(new PredicateCollection(), false, limit, offset, orderBy, lockMode, lockWait, cancellationToken);

    /// <summary>
    /// Reads all the rows of the table with SELECT DISTINCT, so that each entity is read once also with joins towards children, ordered by primary key, optionally a page of them.
    /// DISTINCT compares every mapped column: it costs more with long text or JSON columns, and some databases refuse some types (json on PostgreSQL, text on SQL Server).
    /// </summary>
    /// <param name="limit">The maximum number of rows, or null for all</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last order so that the pages are stable; null to order by primary key only</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities</returns>
    public Task<List<TEntity>> SelectDistinctAllAsync(long? limit = null, long? offset = null, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, CancellationToken cancellationToken = default) => SelectRowsAsync(new PredicateCollection(), true, limit, offset, orderBy, null, LockWait.Wait, cancellationToken);

    /// <summary>
    /// Reads the rows of the table matching the conditions, ordered by primary key, optionally a page of them
    /// </summary>
    /// <param name="where">The conditions, on the columns of the table map and of the joined tables</param>
    /// <param name="limit">The maximum number of rows, or null for all</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last order so that the pages are stable; null to order by primary key only</param>
    /// <param name="lockMode">The row lock to take until the end of the transaction (<c>FOR UPDATE</c> or <c>FOR SHARE</c>), or null for none; it needs a transaction</param>
    /// <param name="lockWait">What to do when the rows are locked by another transaction, wait by default</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities</returns>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="lockMode"/> is set outside a transaction</exception>
    public Task<List<TEntity>> SelectWhereAsync(PredicateCollection where, long? limit = null, long? offset = null, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, LockMode? lockMode = null, LockWait lockWait = LockWait.Wait, CancellationToken cancellationToken = default) => SelectRowsAsync(where, false, limit, offset, orderBy, lockMode, lockWait, cancellationToken);

    /// <summary>
    /// Reads the first row of the table, with the mapped columns, ordered by primary key (or by the columns of <c>orderBy</c>, then the primary key): <c>LIMIT 1</c>
    /// </summary>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last order so that the first row is always the same; null to order by primary key only</param>
    /// <param name="lockMode">The row lock to take until the end of the transaction (<c>FOR UPDATE</c> or <c>FOR SHARE</c>), or null for none; it needs a transaction</param>
    /// <param name="lockWait">What to do when the row is locked by another transaction, wait by default</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entity, or null if the table has no rows (or the joins of the crudder exclude them all)</returns>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="lockMode"/> is set outside a transaction</exception>
    public async Task<TEntity?> SelectFirstAsync(IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, LockMode? lockMode = null, LockWait lockWait = LockWait.Wait, CancellationToken cancellationToken = default) => (await SelectRowsAsync(new PredicateCollection(), false, 1, null, orderBy, lockMode, lockWait, cancellationToken)).FirstOrDefault();

    /// <summary>
    /// Reads the first row of the table matching the conditions, with the mapped columns, ordered by primary key (or by the columns of <c>orderBy</c>, then the primary key): <c>LIMIT 1</c>
    /// </summary>
    /// <param name="where">The conditions, on the columns of the table map and of the joined tables</param>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last order so that the first row is always the same; null to order by primary key only</param>
    /// <param name="lockMode">The row lock to take until the end of the transaction (<c>FOR UPDATE</c> or <c>FOR SHARE</c>), or null for none; it needs a transaction</param>
    /// <param name="lockWait">What to do when the row is locked by another transaction, wait by default</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entity, or null if no row matches</returns>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="lockMode"/> is set outside a transaction</exception>
    public async Task<TEntity?> SelectFirstWhereAsync(PredicateCollection where, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, LockMode? lockMode = null, LockWait lockWait = LockWait.Wait, CancellationToken cancellationToken = default) => (await SelectRowsAsync(where, false, 1, null, orderBy, lockMode, lockWait, cancellationToken)).FirstOrDefault();

    /// <summary>
    /// Reads the rows of the table matching the conditions with SELECT DISTINCT, so that each entity is read once also with joins towards children, ordered by primary key, optionally a page of them.
    /// DISTINCT compares every mapped column, as in <see cref="SelectDistinctAllAsync"/>.
    /// </summary>
    /// <param name="where">The conditions, on the columns of the table map and of the joined tables</param>
    /// <param name="limit">The maximum number of rows, or null for all</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last order so that the pages are stable; null to order by primary key only</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities</returns>
    public Task<List<TEntity>> SelectDistinctWhereAsync(PredicateCollection where, long? limit = null, long? offset = null, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, CancellationToken cancellationToken = default) => SelectRowsAsync(where, true, limit, offset, orderBy, null, LockWait.Wait, cancellationToken);

    /// <summary>
    /// Runs a query written by the caller and reads its rows as entities: the query must return the columns of the table with their names (e.g. with <c>SelectAllColumns(table)</c>), in any order, and no other column with the same name
    /// </summary>
    /// <param name="query">The query</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities</returns>
    public Task<List<TEntity>> SelectQueryAsync(SelectQuery query, CancellationToken cancellationToken = default) => ReadRowsAsync(AddCallerTag(query), cancellationToken);

    /// <summary>
    /// Creates the select that <see cref="SelectWhereAsync"/> runs, with the mapped columns, the joins of the crudder, the sorting and the primary key as the last sorting, without running it:
    /// to add it to a <see cref="CrudderBatch"/> or to change it before <see cref="SelectQueryAsync"/>
    /// </summary>
    /// <param name="where">The conditions, on the columns of the table map and of the joined tables, or null for all the rows</param>
    /// <param name="distinct">Whether to read each entity once, as <see cref="SelectDistinctWhereAsync"/> does</param>
    /// <param name="limit">The maximum number of rows, or null for all</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last sorting</param>
    /// <param name="caller">The method that uses the query, filled in by the compiler, used for the tag</param>
    /// <returns>The select</returns>
    public SelectQuery CreateSelectQuery(PredicateCollection? where = null, bool distinct = false, long? limit = null, long? offset = null, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, [CallerMemberName] string caller = "")
    {
        SelectQuery selectQuery = CreateJoinedSelect(where ?? new PredicateCollection()).Select([.. Table.Columns.Cast<ISqlExpression>()]).Distinct(distinct).Limit(limit).Offset(offset);
        foreach ((ISqlExpression column, SortDirection direction) in orderBy ?? [])
        {
            selectQuery.OrderBy(column, direction);
        }

        //aggiungo la chiave come ultimo ordine, senza le colonne già usate per ordinare, che SQL Server non accetta due volte
        foreach (IColumnMap column in Table.PrimaryKey.Where(key => orderBy?.Any(item => ReferenceEquals(item.Column, key)) != true))
        {
            selectQuery.OrderBy(column);
        }
        return AddCallerTag(selectQuery, caller);
    }

    /// <summary>
    /// Counts every row: with joins towards children an entity is counted once for each related row
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows</returns>
    public Task<long> CountAsync(CancellationToken cancellationToken = default) => CountRowsAsync(new PredicateCollection(), cancellationToken);

    /// <summary>
    /// Counts the rows matching the conditions: with joins towards children an entity is counted once for each related row
    /// </summary>
    /// <param name="where">The conditions</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows</returns>
    public Task<long> CountWhereAsync(PredicateCollection where, CancellationToken cancellationToken = default) => CountRowsAsync(where, cancellationToken);

    /// <summary>
    /// Counts the rows matching the conditions, for <see cref="CountAsync"/> and <see cref="CountWhereAsync"/>
    /// </summary>
    /// <param name="where">The conditions</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tag</param>
    /// <returns>The number of rows</returns>
    private Task<long> CountRowsAsync(PredicateCollection where, CancellationToken cancellationToken, [CallerMemberName] string caller = "") => Session.GetScalarAsync<long>(AddCallerTag(CreateJoinedSelect(where).SelectCount(), caller), cancellationToken);

    /// <summary>
    /// Counts every entity, each once also with joins towards children, as <see cref="CountDistinctWhereAsync"/> does
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of entities</returns>
    public Task<long> CountDistinctAsync(CancellationToken cancellationToken = default) => CountEntitiesAsync(new PredicateCollection(), cancellationToken);

    /// <summary>
    /// Counts the entities matching the conditions, each once also with joins towards children:
    /// <c>COUNT(DISTINCT key)</c>, or with a composite key <c>SELECT COUNT(*) FROM (SELECT DISTINCT key1, key2 ...)</c>, which every database accepts
    /// </summary>
    /// <param name="where">The conditions</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of entities</returns>
    public Task<long> CountDistinctWhereAsync(PredicateCollection where, CancellationToken cancellationToken = default) => CountEntitiesAsync(where, cancellationToken);

    /// <summary>
    /// Counts the entities matching the conditions, each once, for <see cref="CountDistinctAsync"/> and <see cref="CountDistinctWhereAsync"/>
    /// </summary>
    /// <param name="where">The conditions</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tag</param>
    /// <returns>The number of entities</returns>
    private Task<long> CountEntitiesAsync(PredicateCollection where, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        SelectQuery selectQuery = CreateJoinedSelect(where);
        if (Table.PrimaryKey.Count == 1) return Session.GetScalarAsync<long>(AddCallerTag(selectQuery.Select(SqlExpression.Count(Table.PrimaryKey[0], distinct: true)), caller), cancellationToken);
        return Session.GetScalarAsync<long>(AddCallerTag(selectQuery.Select([.. Table.PrimaryKey.Cast<ISqlExpression>()]).Distinct().CreateCountQuery(), caller), cancellationToken);
    }

    /// <summary>
    /// Inserts an entity with the columns set on it, so the others take the default of the database, then reads the row back on the entity:
    /// the auto-increment key when it was not set, the defaults and the generated columns. Where the database has RETURNING it is one statement,
    /// otherwise the key is read with <c>SELECT LAST_INSERT_ID()</c> and the row by primary key, in the same transaction, and a table without primary key is not read back.
    /// An auto-increment key set to 0 is left out, so the database generates it. An entity read from the database has no columns set:
    /// to insert it again (e.g. a copy) mark its columns with its <c>MarkAllColumnsChanged</c> method first, and set its key to 0. The hooks run after the insert.
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows inserted</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on the entity</exception>
    public Task<int> InsertAsync(TEntity entity, CancellationToken cancellationToken = default) => InsertEntityAsync(entity, null, cancellationToken);

    /// <summary>
    /// Inserts an entity as <see cref="InsertAsync(TEntity, CancellationToken)"/> does, skipping the row when the database refuses it, with the native form of the database:
    /// <c>INSERT IGNORE</c> on MySQL and MariaDB, which skips the rows that conflict on a unique key or break a foreign key or a CHECK, and turns other errors (e.g. a value too long) into warnings, adjusting the value;
    /// <c>INSERT OR IGNORE</c> on SQLite, which also skips NOT NULL and CHECK violations; <c>ON CONFLICT DO NOTHING</c> on PostgreSQL, which skips only the unique key and exclusion constraint conflicts. SQL Server has no such form and refuses it.
    /// When the row is skipped nothing is read back, the changes of the entity stay marked and the hooks do not run.
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows inserted: 0 when the row is skipped</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on the entity</exception>
    public Task<int> InsertIgnoreAsync(TEntity entity, CancellationToken cancellationToken = default) => InsertEntityAsync(entity, IgnoreModifier.Instance, cancellationToken);

    /// <summary>
    /// Inserts an entity as <see cref="InsertAsync(TEntity, CancellationToken)"/> does, with a statement modifier of the database, such as the one of a provider package that writes the value of an identity column
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="modifier">The modifier</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method for the tags, such as the extension of a provider package</param>
    /// <returns>The number of rows inserted</returns>
    internal Task<int> InsertAsync(TEntity entity, IQueryModifier modifier, CancellationToken cancellationToken, string caller) => InsertEntityAsync(entity, modifier, cancellationToken, caller);

    /// <summary>
    /// Inserts an entity and reads its row back, for <see cref="InsertAsync(TEntity, CancellationToken)"/>, <see cref="InsertIgnoreAsync"/> and the insert of more entities one at a time
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="modifier">The modifier of the statement, such as the one that skips the rows the database refuses, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tag</param>
    /// <returns>The number of rows inserted</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on the entity</exception>
    private Task<int> InsertEntityAsync(TEntity entity, IQueryModifier? modifier, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        bool isIgnore = modifier is IgnoreModifier;

        //tolgo la chiave auto-increment impostata a 0, così la genera il database su ogni database (MySQL la genera, PostgreSQL scriverebbe 0)
        List<(IColumnMap Column, object? Value)> values = [.. GetInsertValues(entity).Where(IsWritten)];
        bool isKeyGenerated = GeneratedKeyColumn != null && !values.Any(value => ReferenceEquals(value.Column, GeneratedKeyColumn));

        //costruisco la query con le sole colonne impostate e preparo per gli hook le colonne scritte, prima che la rilettura azzeri le modifiche
        if (values.Count == 0) throw new InvalidOperationException("No column is set on the entity, besides an auto-increment key at 0: set at least one before inserting it");
        InsertQuery insertQuery = AddCallerTag(new InsertQuery().Into(Table).Values([.. values.Select(value => (value.Column.Name, value.Value))]), caller);
        if (modifier != null)
        {
            insertQuery.AddModifier(modifier);
        }
        IReadOnlyList<ColumnChange> changes = Hooks.Count == 0 ? [] : [.. GetColumnChanges(entity).Where(change => values.Any(value => ReferenceEquals(value.Column, change.Column))).Select(change => change with { OldValue = null })];
        return RunWriteAsync(async ct =>
        {
            //senza effetti automatici conosco già i valori scritti e non rileggo la riga
            if (!IsReadAfterInsert && values.Count == Table.Columns.Count() && !isIgnore)
            {
                int affected = await Session.ExecuteAsync(insertQuery, ct);
                if (affected > 0)
                {
                    entity.ClearChangedColumns();
                }
                return affected;
            }

            //dove c'è RETURNING leggo la riga inserita nella stessa istruzione
            if (Session.Dialect.CanReturn)
            {
                List<TEntity> stored = await ReadRowsAsync(insertQuery.Returning([.. Table.Columns]), ct);
                if (stored.Count > 0) entity.Hydrate(stored[0]);
                return stored.Count;
            }

            //dove il driver esegue batch mando l'insert e la select della riga in un solo giro, senza transazione perché il batch gira su una connessione sola e LAST_INSERT_ID() è la sua
            if (Session.CanBatch && !isIgnore)
            {
                object?[] keyValues = GetPrimaryKeyValues(entity);
                int generatedKeyIndex = isKeyGenerated ? Table.PrimaryKey.ToList().FindIndex(column => ReferenceEquals(column, GeneratedKeyColumn)) : -1;
                if (generatedKeyIndex >= 0)
                {
                    keyValues[generatedKeyIndex] = Session.Dialect.GetLastInsertId();
                }
                SelectQuery rowQuery = AddCallerTag(new SelectQuery().Select([.. Table.Columns.Cast<ISqlExpression>()]).From(Table).Where(CreatePrimaryKeyFilter(keyValues)), caller);
                await using DbBatchReader batchReader = await Session.GetBatchReaderAsync([insertQuery, rowQuery], new BatchOptions(_prepared), ct);

                //salto il risultato dell'insert, che per alcuni driver è un risultato vuoto, e leggo la riga della select
                TEntity? stored = null;
                do
                {
                    if (await batchReader.Reader.ReadAsync(ct))
                    {
                        stored = CreateRowReader(batchReader.Reader)(batchReader.Reader);
                        break;
                    }
                }
                while (await batchReader.Reader.NextResultAsync(ct));
                if (stored != null)
                {
                    entity.Hydrate(stored);
                }
                else
                {
                    entity.ClearChangedColumns();
                }
                return 1;
            }

            //altrimenti leggo la chiave generata con LAST_INSERT_ID() e la riga per chiave primaria, nella stessa transazione dell'insert
            int inserted = 0;
            await Session.RunInTransactionAsync(async transactionToken =>
            {
                inserted = await Session.ExecuteAsync(insertQuery, transactionToken);

                //senza righe inserite (anche saltate da Ignore) non leggo la chiave, perché LAST_INSERT_ID() restituirebbe quella di un insert precedente
                if (inserted == 0) return;
                if (isKeyGenerated && await Session.GetScalarAsync<long?>(AddCallerTag(new SelectQuery().Select(Session.Dialect.GetLastInsertId()), caller), transactionToken) is long key) SetGeneratedKey(entity, key);
                TEntity? stored = await GetStoredEntityAsync(entity, transactionToken, caller);
                if (stored != null) entity.Hydrate(stored);
            }, cancellationToken: ct);
            if (inserted > 0) entity.ClearChangedColumns();
            return inserted;
        }, ct => RunHooksAsync(CrudderAction.Insert, entity, changes, ct), cancellationToken);
    }

    /// <summary>
    /// Inserts more entities as <see cref="InsertAsync(TEntity, CancellationToken)"/> does, one INSERT for each entity, reading each row back and running the hooks, in a transaction.
    /// Where the driver supports batches the statements go in one round trip for every 500 entities, as EF Core does: with RETURNING where the database has it,
    /// otherwise with a select by primary key after each INSERT, with <c>LAST_INSERT_ID()</c> for the generated key. Every entity is checked before writing; if a later batch or a hook fails,
    /// the transaction is rolled back but the entities of the batches already written keep the values read back. For the fastest insert without read back use <see cref="BulkInsertAsync"/>.
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows inserted</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity</exception>
    public Task<int> InsertManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) => InsertEntitiesAsync(entities, false, cancellationToken);

    /// <summary>
    /// Inserts more entities as <see cref="InsertManyAsync"/> does, skipping the rows the database refuses as <see cref="InsertIgnoreAsync"/> does:
    /// the skipped entities are not read back, keep their changes marked and do not run the hooks. On the databases without RETURNING (MySQL) the entities
    /// are inserted one at a time, since a select after a skipped row would read the key of another one.
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows inserted, without the skipped ones</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity</exception>
    public Task<int> InsertManyIgnoreAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) => InsertEntitiesAsync(entities, true, cancellationToken);

    /// <summary>
    /// Inserts more entities and reads their rows back, for <see cref="InsertManyAsync"/> and <see cref="InsertManyIgnoreAsync"/>
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="isIgnore">Whether the rows the database refuses are skipped</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tags</param>
    /// <returns>The number of rows inserted</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity</exception>
    private async Task<int> InsertEntitiesAsync(IEnumerable<TEntity> entities, bool isIgnore, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        List<TEntity> list = [.. entities];
        if (list.Count == 0) return 0;
        int inserted = 0;
        await Session.RunInTransactionAsync(async ct =>
        {
            //se il driver non esegue batch inserisco le entità una alla volta, e così anche con Ignore senza RETURNING, perché la select per chiave dopo una riga saltata leggerebbe con LAST_INSERT_ID() la chiave di un'altra riga
            if (!Session.CanBatch || (isIgnore && !Session.Dialect.CanReturn))
            {
                foreach (TEntity entity in list)
                {
                    inserted += await InsertEntityAsync(entity, isIgnore ? IgnoreModifier.Instance : null, ct, caller);
                }
                return;
            }

            //preparo per ogni entità la query con le colonne impostate, se la chiave è generata e le colonne scritte per gli hook, verificando tutte le entità prima di scrivere
            List<(TEntity Entity, InsertQuery Query, bool IsKeyGenerated, bool RequiresRead, IReadOnlyList<ColumnChange> Changes)> rows = [];
            foreach (TEntity entity in list)
            {
                List<(IColumnMap Column, object? Value)> values = [.. GetInsertValues(entity).Where(IsWritten)];
                if (values.Count == 0) throw new InvalidOperationException("No column is set on an entity, besides an auto-increment key at 0: set at least one before inserting it");
                InsertQuery insertQuery = AddCallerTag(new InsertQuery().Into(Table).Values([.. values.Select(value => (value.Column.Name, value.Value))]), caller);
                if (isIgnore) insertQuery.Ignore();
                IReadOnlyList<ColumnChange> changes = Hooks.Count == 0 ? [] : [.. GetColumnChanges(entity).Where(change => values.Any(value => ReferenceEquals(value.Column, change.Column))).Select(change => change with { OldValue = null })];
                rows.Add((entity, insertQuery, GeneratedKeyColumn != null && !values.Any(value => ReferenceEquals(value.Column, GeneratedKeyColumn)), IsReadAfterInsert || values.Count < Table.Columns.Count(), changes));
            }

            foreach ((TEntity Entity, InsertQuery Query, bool IsKeyGenerated, bool RequiresRead, IReadOnlyList<ColumnChange> Changes)[] chunk in rows.Chunk(INSERT_BATCH_SIZE))
            {
                //senza valori assegnati dal database mantengo il batch: senza IGNORE ogni insert scrive una riga o fallisce
                if (!isIgnore && chunk.All(row => !row.RequiresRead))
                {
                    await using (DbBatchReader batchReader = await Session.GetBatchReaderAsync(chunk.Select(row => (IQuery)row.Query).ToArray(), new BatchOptions(_prepared), ct))
                    {
                        while (await batchReader.Reader.NextResultAsync(ct))
                        {
                        }
                    }
                    foreach ((TEntity Entity, InsertQuery Query, bool IsKeyGenerated, bool RequiresRead, IReadOnlyList<ColumnChange> Changes) row in chunk)
                    {
                        inserted++;
                        row.Entity.ClearChangedColumns();
                        await RunHooksAsync(CrudderAction.Insert, row.Entity, row.Changes, ct);
                    }
                    continue;
                }

                //metto nel batch ogni insert con la rilettura della sua riga: RETURNING dove c'è, altrimenti una select per chiave primaria con LAST_INSERT_ID() per la chiave generata
                List<IQuery> queries = [];
                foreach ((TEntity entity, InsertQuery insertQuery, bool isKeyGenerated, _, _) in chunk)
                {
                    if (Session.Dialect.CanReturn)
                    {
                        queries.Add(insertQuery.Returning([.. Table.Columns]));
                        continue;
                    }
                    queries.Add(insertQuery);
                    object?[] keyValues = GetPrimaryKeyValues(entity);
                    int generatedKeyIndex = isKeyGenerated ? Table.PrimaryKey.ToList().FindIndex(column => ReferenceEquals(column, GeneratedKeyColumn)) : -1;
                    if (generatedKeyIndex >= 0) keyValues[generatedKeyIndex] = Session.Dialect.GetLastInsertId();
                    queries.Add(AddCallerTag(new SelectQuery().Select([.. Table.Columns.Cast<ISqlExpression>()]).From(Table).Where(CreatePrimaryKeyFilter(keyValues)), caller));
                }

                //leggo le righe nell'ordine del batch, dove una riga mancante vuol dire che l'insert non l'ha scritta (RETURNING) o non l'ha trovata (select)
                List<bool> isWritten = [];
                await using (DbBatchReader batchReader = await Session.GetBatchReaderAsync(queries, new BatchOptions(_prepared), ct))
                {
                    Func<DbDataReader, TEntity>? read = null;
                    for (int i = 0; i < chunk.Length; i++)
                    {
                        if (i > 0) await batchReader.Reader.NextResultAsync(ct);
                        bool hasRow = await batchReader.Reader.ReadAsync(ct);
                        if (hasRow)
                        {
                            read ??= CreateRowReader(batchReader.Reader);
                            chunk[i].Entity.Hydrate(read(batchReader.Reader));
                        }
                        else if (!Session.Dialect.CanReturn)
                        {
                            chunk[i].Entity.ClearChangedColumns();
                        }
                        isWritten.Add(hasRow || !Session.Dialect.CanReturn);
                    }
                }
                inserted += isWritten.Count(written => written);

                //eseguo gli hook di ogni entità inserita, nella transazione
                for (int i = 0; i < chunk.Length; i++)
                {
                    if (isWritten[i]) await RunHooksAsync(CrudderAction.Insert, chunk[i].Entity, chunk[i].Changes, ct);
                }
            }
        }, cancellationToken: cancellationToken);
        return inserted;
    }

    /// <summary>
    /// Inserts more entities with multi-row INSERTs, one for each set of columns set on the entities, split so that each command stays within the parameter limit of the database, in a transaction:
    /// the fastest insert, which writes the rows and does not come back to the entities. Keys, defaults and generated columns are not read back,
    /// since a database does not guarantee consecutive keys for the rows of one statement, and the hooks do not run; use <see cref="InsertManyAsync"/> for them.
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows inserted</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity</exception>
    public Task<int> BulkInsertAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) => BulkInsertEntitiesAsync(entities, false, cancellationToken);

    /// <summary>
    /// Inserts more entities as <see cref="BulkInsertAsync"/> does, skipping each row the database refuses as <see cref="InsertIgnoreAsync"/> does, while the other rows of the same statement are written.
    /// The rows are not read back, so the skipped ones cannot be told apart: the changes of every entity are cleared, as with <see cref="BulkInsertAsync"/>
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows inserted, without the skipped ones</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity</exception>
    public Task<int> BulkInsertIgnoreAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) => BulkInsertEntitiesAsync(entities, true, cancellationToken);

    /// <summary>
    /// Inserts more entities with multi-row INSERTs, for <see cref="BulkInsertAsync"/> and <see cref="BulkInsertIgnoreAsync"/>
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="isIgnore">Whether the rows the database refuses are skipped</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tags</param>
    /// <returns>The number of rows inserted</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity</exception>
    private Task<int> BulkInsertEntitiesAsync(IEnumerable<TEntity> entities, bool isIgnore, CancellationToken cancellationToken, [CallerMemberName] string caller = "") =>
        BulkWriteAsync(entities, async (session, columns, rows, ct) =>
        {
            //divido ogni gruppo nei limiti dei parametri e delle righe di un comando
            int inserted = 0;
            foreach (object?[][] chunk in rows.Chunk(Math.Clamp(session.Dialect.MaxParameterCount / columns.Count, 1, session.Dialect.MaxInsertRowCount)))
            {
                InsertQuery insertQuery = new InsertQuery().Into(Table).Rows(chunk, row => [.. columns.Select((column, index) => (column.Name, row[index]))]);
                if (isIgnore) insertQuery.Ignore();
                inserted += await session.ExecuteAsync(AddCallerTag(insertQuery, caller), ct);
            }
            return inserted;
        }, cancellationToken);

    /// <summary>
    /// Writes more entities with a writer of the caller, for the bulk loads that depend on the database, such as the provider packages: the written columns of each entity are taken as <see cref="BulkInsertAsync"/> takes them
    /// (an auto-increment key set to 0 is left to the database), the rows are grouped by the same columns because a writer works on one set of columns at a time, and all the groups are written in one transaction.
    /// No hook runs and the rows are not read back; when it ends the changes of every entity are cleared
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="writer">Writes the rows of a group, given the session, the columns and the converted values of each row in the order of the columns, and returns the number of rows written</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The sum of the numbers returned by the writer</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity</exception>
    public async Task<int> BulkWriteAsync(IEnumerable<TEntity> entities, Func<QuerySession, IReadOnlyList<IColumnMap>, IReadOnlyList<object?[]>, CancellationToken, Task<int>> writer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(writer);
        List<(TEntity Entity, IReadOnlyList<(IColumnMap Column, object? Value)> Values)> rows = [.. entities.Select(entity => (entity, (IReadOnlyList<(IColumnMap Column, object? Value)>)[.. GetInsertValues(entity).Where(IsWritten)]))];
        if (rows.Count == 0) return 0;
        if (rows.Any(row => row.Values.Count == 0)) throw new InvalidOperationException("No column is set on an entity: set at least one before inserting it");

        //raggruppo le righe per posizioni delle colonne impostate
        List<IColumnMap> tableColumns = [.. Table.Columns];
        int written = 0;
        await Session.RunInTransactionAsync(async ct =>
        {
            foreach (IGrouping<string, (TEntity Entity, IReadOnlyList<(IColumnMap Column, object? Value)> Values)> group in rows.GroupBy(row => string.Join(",", row.Values.Select(value => tableColumns.IndexOf(value.Column)))))
            {
                written += await writer(Session, [.. group.First().Values.Select(value => value.Column)], [.. group.Select(row => row.Values.Select(value => value.Value).ToArray())], ct);
            }
        }, cancellationToken: cancellationToken);
        foreach ((TEntity entity, _) in rows)
        {
            entity.ClearChangedColumns();
        }
        return written;
    }

    /// <summary>
    /// Updates the row of an entity, found by its current primary key, with the columns changed on it; when the update may change other columns (generated, ON UPDATE) the row is read back on the entity.
    /// The primary key is never changed: changing it on the entity selects another row. When no row is updated the changes stay marked, e.g. to insert the entity instead.
    /// The hooks run after the update, when a row is updated.
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows updated: 0 if the row does not exist or no column is changed, in which case no query runs</returns>
    public Task<int> UpdateAsync(TEntity entity, CancellationToken cancellationToken = default) => UpdateEntityAsync(entity, null, cancellationToken);

    /// <summary>
    /// Updates the row of an entity as <see cref="UpdateAsync(TEntity, CancellationToken)"/> does, with a statement modifier of the database, such as the one of a provider package that skips the rows the database refuses (e.g. <c>IgnoreModifier.Instance</c>).
    /// When the modifier skips a row the hooks do not run, and the rows written are counted
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="modifier">The modifier, written after the statement keyword, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method for the tags, such as the Ignore extension of a provider package; the name of this method when not given</param>
    /// <returns>The number of rows updated, without the skipped ones</returns>
    internal Task<int> UpdateAsync(TEntity entity, IQueryModifier? modifier, CancellationToken cancellationToken = default, string caller = nameof(UpdateAsync)) => UpdateEntityAsync(entity, modifier, cancellationToken, caller);

    /// <summary>
    /// Updates the row of an entity and reads it back when needed, for <see cref="UpdateAsync(TEntity, CancellationToken)"/> and the update of more entities
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="modifier">The modifier that skips the rows the database refuses, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tags</param>
    /// <returns>The number of rows updated</returns>
    /// <exception cref="NotSupportedException">Thrown with Ignore when the database cannot skip the refused rows (PostgreSQL) or count them (MariaDB)</exception>
    private Task<int> UpdateEntityAsync(TEntity entity, IQueryModifier? modifier, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        bool isIgnore = modifier != null;
        if (isIgnore && !Session.Dialect.CanCountIgnoredUpdates) throw new NotSupportedException($"{Session.Dialect.GetType().Name} cannot update skipping the rows it refuses and count them: the database does not tell the rows it skips");
        //preparo la query e per gli hook le colonne cambiate, prima che la rilettura azzeri le modifiche
        IReadOnlyList<(IColumnMap Column, object? Value)> values = [.. Table.Columns.Where(column => !column.IsGenerated && !column.IsPrimaryKey && entity.IsColumnChanged(column)).Select(column => (column, GetColumnValue(entity, column, true)))];
        if (values.Count == 0) return Task.FromResult(0);
        UpdateQuery updateQuery = AddCallerTag(new UpdateQuery().Update(Table).Where(CreatePrimaryKeyFilter(GetPrimaryKeyValues(entity))), caller);
        if (modifier != null) updateQuery.AddModifier(modifier);
        foreach ((IColumnMap column, object? value) in values)
        {
            updateQuery.Set(column.Name, value);
        }
        IReadOnlyList<ColumnChange> changes = Hooks.Count == 0 ? [] : [.. GetColumnChanges(entity).Where(change => values.Any(value => ReferenceEquals(value.Column, change.Column)))];
        return RunWriteAsync(async ct =>
        {
            //dove il driver esegue batch e l'update può aver cambiato colonne che non ho scritto, mando l'update e la select della riga in un solo giro, senza transazione perché il batch gira su una connessione sola
            //se il driver conta anche le righe scritte dai trigger eseguo invece l'update da solo, perché la sessione ne chieda il conteggio al database
            bool isCountedByDatabase = Table.HasTriggers && Session.Dialect.OwnRowCountSql != null;
            if (IsReadAfterUpdate && !isIgnore && !isCountedByDatabase && Session.CanBatch)
            {
                SelectQuery rowQuery = AddCallerTag(new SelectQuery().Select([.. Table.Columns.Cast<ISqlExpression>()]).From(Table).Where(CreatePrimaryKeyFilter(GetPrimaryKeyValues(entity))), caller);
                int affected;
                TEntity? readRow = null;
                await using (DbBatchReader batchReader = await Session.GetBatchReaderAsync([updateQuery, rowQuery], new BatchOptions(_prepared), ct))
                {
                    //salto il risultato dell'update, che per alcuni driver è un risultato vuoto, e leggo la riga della select
                    do
                    {
                        if (await batchReader.Reader.ReadAsync(ct))
                        {
                            readRow = CreateRowReader(batchReader.Reader)(batchReader.Reader);
                            break;
                        }
                    }
                    while (await batchReader.Reader.NextResultAsync(ct));
                    await batchReader.Reader.CloseAsync();
                    affected = batchReader.Reader.RecordsAffected;
                }

                //se l'update non ha toccato righe lascio l'entità com'è, con le modifiche ancora segnate
                if (affected <= 0)
                {
                    return 0;
                }
                if (readRow != null)
                {
                    entity.Hydrate(readRow);
                }
                else
                {
                    entity.ClearChangedColumns();
                }
                return affected;
            }

            //rileggo la riga quando l'update può aver cambiato colonne che non ho scritto, altrimenti segno solo le colonne come scritte
            int updated = await Session.ExecuteAsync(updateQuery, ct);

            //con Ignore tolgo la riga saltata che il driver conta comunque tra le righe trovate (MySqlConnector)
            if (isIgnore && updated > 0) updated = Math.Max(0, updated - await Session.Dialect.GetSkippedRowCountAsync(Session, ct));
            if (updated == 0) return 0;
            //con Ignore rileggo sempre la riga, perché il database può averne adattato i valori (MySQL)
            TEntity? stored = IsReadAfterUpdate || isIgnore ? await GetStoredEntityAsync(entity, ct, caller) : null;
            if (stored != null) entity.Hydrate(stored);
            else entity.ClearChangedColumns();
            return updated;
        }, ct => RunHooksAsync(CrudderAction.Update, entity, changes, ct), cancellationToken);
    }

    /// <summary>
    /// Reads the row of an entity again, found by primary key and without the joins of the crudder, and copies its values on the entity, discarding the changes not written
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>True if the row exists</returns>
    public async Task<bool> RefreshAsync(TEntity entity, CancellationToken cancellationToken = default)
    {
        TEntity? stored = await GetStoredEntityAsync(entity, cancellationToken);
        if (stored != null) entity.Hydrate(stored);
        return stored != null;
    }

    /// <summary>
    /// Updates the rows of more entities, one UPDATE each, in a transaction; each statement is tagged with the name of this method
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows updated</returns>
    public Task<int> UpdateManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) => UpdateEntitiesAsync(entities, null, cancellationToken);

    /// <summary>
    /// Updates the rows of more entities as <see cref="UpdateManyAsync(IEnumerable{TEntity}, CancellationToken)"/> does, with a statement modifier of the database, such as the one of a provider package that skips the rows the database refuses (e.g. <c>IgnoreModifier.Instance</c>).
    /// When the modifier skips a row the hooks do not run, and the rows written are counted
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="modifier">The modifier, written after the statement keyword, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method for the tags, such as the Ignore extension of a provider package; the name of this method when not given</param>
    /// <returns>The number of rows updated, without the skipped ones</returns>
    internal Task<int> UpdateManyAsync(IEnumerable<TEntity> entities, IQueryModifier? modifier, CancellationToken cancellationToken = default, string caller = nameof(UpdateManyAsync)) => UpdateEntitiesAsync(entities, modifier, cancellationToken, caller);

    /// <summary>
    /// Updates the rows of more entities, one UPDATE each, in a transaction, for the update of more entities
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="modifier">The modifier that skips the rows the database refuses, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tags</param>
    /// <returns>The number of rows updated</returns>
    /// <exception cref="NotSupportedException">Thrown with Ignore when the database cannot skip the refused rows (PostgreSQL) or count them (MariaDB)</exception>
    private async Task<int> UpdateEntitiesAsync(IEnumerable<TEntity> entities, IQueryModifier? modifier, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        bool isIgnore = modifier != null;
        if (isIgnore && !Session.Dialect.CanCountIgnoredUpdates) throw new NotSupportedException($"{Session.Dialect.GetType().Name} cannot update skipping the rows it refuses and count them: the database does not tell the rows it skips");
        int updated = 0;
        await Session.RunInTransactionAsync(async ct =>
        {
            foreach (TEntity entity in entities)
            {
                updated += await UpdateEntityAsync(entity, modifier, ct, caller);
            }
        }, cancellationToken: cancellationToken);
        return updated;
    }

    /// <summary>
    /// Deletes the row of an entity, found by primary key; the hooks run after the delete, when a row is deleted
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows deleted: 0 if the row does not exist</returns>
    public Task<int> DeleteAsync(TEntity entity, CancellationToken cancellationToken = default) => DeleteEntityAsync(entity, null, cancellationToken);

    /// <summary>
    /// Deletes the row of an entity as <see cref="DeleteAsync(TEntity, CancellationToken)"/> does, with a statement modifier of the database, such as the one of a provider package that skips the rows the database refuses (e.g. <c>IgnoreModifier.Instance</c>).
    /// When the modifier skips a row the hooks do not run, and the rows written are counted
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="modifier">The modifier, written after the statement keyword, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method for the tags, such as the Ignore extension of a provider package; the name of this method when not given</param>
    /// <returns>The number of rows deleted, without the skipped ones</returns>
    internal Task<int> DeleteAsync(TEntity entity, IQueryModifier? modifier, CancellationToken cancellationToken = default, string caller = nameof(DeleteAsync)) => DeleteEntityAsync(entity, modifier, cancellationToken, caller);

    /// <summary>
    /// Deletes the row of an entity, found by primary key, for the delete of an entity
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <param name="modifier">The modifier that skips the rows the database refuses, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tags</param>
    /// <returns>The number of rows deleted</returns>
    /// <exception cref="NotSupportedException">Thrown with Ignore when the database has no DELETE that skips the rows it refuses</exception>
    private Task<int> DeleteEntityAsync(TEntity entity, IQueryModifier? modifier, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        DeleteQuery deleteQuery = AddCallerTag(new DeleteQuery().From(Table).Where(CreatePrimaryKeyFilter(GetPrimaryKeyValues(entity))), caller);
        if (modifier != null) deleteQuery.AddModifier(modifier);
        return RunWriteAsync(ct => Session.ExecuteAsync(deleteQuery, ct), ct => RunHooksAsync(CrudderAction.Delete, entity, [], ct), cancellationToken);
    }

    /// <summary>
    /// Deletes the rows of more entities, one DELETE each, in a transaction; each statement is tagged with the name of this method
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows deleted</returns>
    public Task<int> DeleteManyAsync(IEnumerable<TEntity> entities, CancellationToken cancellationToken = default) => DeleteEntitiesAsync(entities, null, cancellationToken);

    /// <summary>
    /// Deletes the rows of more entities as <see cref="DeleteManyAsync(IEnumerable{TEntity}, CancellationToken)"/> does, with a statement modifier of the database, such as the one of a provider package that skips the rows the database refuses (e.g. <c>IgnoreModifier.Instance</c>).
    /// When the modifier skips a row the hooks do not run, and the rows written are counted
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="modifier">The modifier, written after the statement keyword, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method for the tags, such as the Ignore extension of a provider package; the name of this method when not given</param>
    /// <returns>The number of rows deleted, without the skipped ones</returns>
    internal Task<int> DeleteManyAsync(IEnumerable<TEntity> entities, IQueryModifier? modifier, CancellationToken cancellationToken = default, string caller = nameof(DeleteManyAsync)) => DeleteEntitiesAsync(entities, modifier, cancellationToken, caller);

    /// <summary>
    /// Deletes the rows of more entities, one DELETE each, in a transaction, for the delete of more entities
    /// </summary>
    /// <param name="entities">The entities</param>
    /// <param name="modifier">The modifier that skips the rows the database refuses, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tags</param>
    /// <returns>The number of rows deleted</returns>
    /// <exception cref="NotSupportedException">Thrown with Ignore when the database has no DELETE that skips the rows it refuses</exception>
    private async Task<int> DeleteEntitiesAsync(IEnumerable<TEntity> entities, IQueryModifier? modifier, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        int deleted = 0;
        await Session.RunInTransactionAsync(async ct =>
        {
            foreach (TEntity entity in entities)
            {
                deleted += await DeleteEntityAsync(entity, modifier, ct, caller);
            }
        }, cancellationToken: cancellationToken);
        return deleted;
    }

    /// <summary>
    /// Deletes the rows matching the conditions; empty conditions are refused, to protect from deleting the whole table by mistake: <see cref="DeleteAllAsync(CancellationToken)"/> deletes every row.
    /// The joins are not used: a crudder with joins refuses it, rather than deleting rows they would not select.
    /// </summary>
    /// <param name="where">The conditions on the table, at least one</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows deleted</returns>
    /// <exception cref="InvalidOperationException">Thrown when the conditions are empty, or the crudder has joins</exception>
    public Task<int> DeleteWhereAsync(PredicateCollection where, CancellationToken cancellationToken = default) => DeleteRowsAsync(where, false, null, cancellationToken);

    /// <summary>
    /// Deletes the rows matching the conditions as <see cref="DeleteWhereAsync(PredicateCollection, CancellationToken)"/> does, with a statement modifier of the database, such as the one of a provider package that skips the rows the database refuses (e.g. <c>IgnoreModifier.Instance</c>).
    /// When the modifier skips a row the hooks do not run, and the rows written are counted
    /// </summary>
    /// <param name="where">The conditions on the table, at least one</param>
    /// <param name="modifier">The modifier, written after the statement keyword, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method for the tags, such as the Ignore extension of a provider package; the name of this method when not given</param>
    /// <returns>The number of rows deleted, without the skipped ones</returns>
    internal Task<int> DeleteWhereAsync(PredicateCollection where, IQueryModifier? modifier, CancellationToken cancellationToken = default, string caller = nameof(DeleteWhereAsync)) => DeleteRowsAsync(where, false, modifier, cancellationToken, caller);

    /// <summary>
    /// Deletes every row of the table, with no conditions: unlike <see cref="DeleteWhereAsync(PredicateCollection, CancellationToken)"/>, which refuses empty conditions, this is the explicit way to empty the table.
    /// It is a DELETE, not a TRUNCATE: it fires the triggers and does not reset the auto-increment values. The joins are not used: a crudder with joins refuses it.
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows deleted</returns>
    /// <exception cref="InvalidOperationException">Thrown when the crudder has joins</exception>
    public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default) => DeleteRowsAsync(new PredicateCollection(), true, null, cancellationToken);

    /// <summary>
    /// Deletes every row of the table as <see cref="DeleteAllAsync(CancellationToken)"/> does, with a statement modifier of the database, such as the one of a provider package that skips the rows the database refuses (e.g. <c>IgnoreModifier.Instance</c>).
    /// When the modifier skips a row the hooks do not run, and the rows written are counted
    /// </summary>
    /// <param name="modifier">The modifier, written after the statement keyword, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method for the tags, such as the Ignore extension of a provider package; the name of this method when not given</param>
    /// <returns>The number of rows deleted, without the skipped ones</returns>
    internal Task<int> DeleteAllAsync(IQueryModifier? modifier, CancellationToken cancellationToken = default, string caller = nameof(DeleteAllAsync)) => DeleteRowsAsync(new PredicateCollection(), true, modifier, cancellationToken, caller);

    /// <summary>
    /// Deletes the rows matching the conditions, or every row, for the delete methods without an entity
    /// </summary>
    /// <param name="where">The conditions on the table</param>
    /// <param name="isAllRows">Whether empty conditions mean every row</param>
    /// <param name="modifier">The modifier that skips the rows the database refuses, or null for none</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tags</param>
    /// <returns>The number of rows deleted</returns>
    /// <exception cref="InvalidOperationException">Thrown when the crudder has joins, or the conditions are empty and every row is not meant</exception>
    /// <exception cref="NotSupportedException">Thrown with Ignore when the database has no DELETE that skips the rows it refuses</exception>
    private Task<int> DeleteRowsAsync(PredicateCollection where, bool isAllRows, IQueryModifier? modifier, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        if (_joins.Count > 0) throw new InvalidOperationException($"{caller} does not use the joins: use a crudder without them");
        DeleteQuery deleteQuery = AddCallerTag(new DeleteQuery().From(Table).Where(where), caller);
        if (isAllRows) deleteQuery.WithoutWhere();
        if (modifier != null) deleteQuery.AddModifier(modifier);
        return Session.ExecuteAsync(deleteQuery, cancellationToken);
    }

    /// <summary>
    /// Reads the entity with the given primary key, for the generated <c>SelectByPrimaryKeyAsync</c>
    /// </summary>
    /// <param name="keyValues">The key values, in the order of the primary key of the table map</param>
    /// <param name="lockMode">The row lock to take until the end of the transaction, or null for none; it needs a transaction</param>
    /// <param name="lockWait">What to do when the row is locked by another transaction</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tag</param>
    /// <returns>The entity, or null if it does not exist or the joins exclude it</returns>
    protected async Task<TEntity?> SelectByKeyAsync(object?[] keyValues, LockMode? lockMode = null, LockWait lockWait = LockWait.Wait, CancellationToken cancellationToken = default, [CallerMemberName] string caller = "") => (await SelectRowsAsync(CreatePrimaryKeyFilter(keyValues), false, 1, null, null, lockMode, lockWait, cancellationToken, caller)).FirstOrDefault();

    /// <summary>
    /// Tags a query with the crudder and the calling method, if <see cref="TagQueries"/> is set, and gives it the preparation chosen for the crudder (<see cref="SetPrepared"/>) when it has no choice of its own
    /// </summary>
    /// <typeparam name="TQuery">The query type</typeparam>
    /// <param name="query">The query</param>
    /// <param name="caller">The calling method, filled in by the compiler</param>
    /// <returns>The same query</returns>
    protected internal TQuery AddCallerTag<TQuery>(TQuery query, [CallerMemberName] string caller = "") where TQuery : QueryBase<TQuery>
    {
        //ogni query del crudder passa da qui: è il punto unico dove applicare la scelta del crudder senza coprire quella della query
        if (query.GetPrepared() is null && _prepared is not null) query.SetPrepared(_prepared);
        return TagQueries ? query.AddTag($"{GetType().Name}.{caller}") : query;
    }

    /// <summary>
    /// Reads the rows matching the conditions, ordered by primary key
    /// </summary>
    /// <param name="where">The conditions</param>
    /// <param name="distinct">Whether to read with SELECT DISTINCT</param>
    /// <param name="limit">The maximum number of rows, or null for all</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="orderBy">The columns to order by before the primary key, or null</param>
    /// <param name="lockMode">The row lock to take, or null for none</param>
    /// <param name="lockWait">What to do when the rows are locked by another transaction</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tag</param>
    /// <returns>The entities</returns>
    private Task<List<TEntity>> SelectRowsAsync(PredicateCollection where, bool distinct, long? limit, long? offset, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy, LockMode? lockMode, LockWait lockWait, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        SelectQuery selectQuery = CreateSelectQuery(where, distinct, limit, offset, orderBy, caller);
        if (lockMode != null)
        {
            //un lock di riga fuori da una transazione si rilascia subito: non protegge nulla, quindi lo rifiuto
            if (!Session.InTransaction) throw new InvalidOperationException("A row lock needs a transaction: run the read in RunInTransactionAsync or in the transaction of the caller");
            if (lockMode == LockMode.Update) selectQuery.ForUpdate(lockWait);
            else selectQuery.ForShare(lockWait);
        }
        return ReadRowsAsync(selectQuery, cancellationToken);
    }

    /// <summary>
    /// Gets changed writable column values while leaving omitted conversions unevaluated
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <returns>The insert candidates</returns>
    private IReadOnlyList<(IColumnMap Column, object? Value)> GetInsertValues(TEntity entity) => [.. Table.Columns.Where(column => !column.IsGenerated && entity.IsColumnChanged(column)).Select(column => (column, GetColumnValue(entity, column, true)))];

    /// <summary>
    /// Gets primary key values in the explicit order of the table map
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <returns>The converted key values</returns>
    private object?[] GetPrimaryKeyValues(TEntity entity) => [.. Table.PrimaryKey.Select(column => GetColumnValue(entity, column, true))];

    /// <summary>
    /// Gets raw changed values for hooks without applying database conversions
    /// </summary>
    /// <param name="entity">The entity</param>
    /// <returns>The original and current values of writable changed columns</returns>
    private IReadOnlyList<ColumnChange> GetColumnChanges(TEntity entity) => [.. Table.Columns.Where(column => !column.IsGenerated && entity.IsColumnChanged(column)).Select(column => new ColumnChange(column, entity.GetOriginalValue(column), GetColumnValue(entity, column, false)))];

    /// <summary>
    /// Gets whether a column set on an entity is written by an insert: every one but the auto-increment key set to 0, which the database generates
    /// </summary>
    /// <param name="value">The column and its value</param>
    /// <returns>True if the column is written</returns>
    private bool IsWritten((IColumnMap Column, object? Value) value) => !value.Column.IsAutoIncrement || value.Value == null || Convert.ToDecimal(value.Value, CultureInfo.InvariantCulture) != 0;

    /// <summary>
    /// Runs a write on the row of an entity: alone when there are no hooks, otherwise in a transaction with the hooks after it, when it writes a row
    /// </summary>
    /// <param name="write">Writes the row and returns the number of rows written</param>
    /// <param name="runHooks">Runs the hooks of the write</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows written</returns>
    private async Task<int> RunWriteAsync(Func<CancellationToken, Task<int>> write, Func<CancellationToken, Task> runHooks, CancellationToken cancellationToken)
    {
        if (Hooks.Count == 0) return await write(cancellationToken);
        int written = 0;
        await Session.RunInTransactionAsync(async ct =>
        {
            written = await write(ct);
            if (written > 0) await runHooks(ct);
        }, cancellationToken: cancellationToken);
        return written;
    }

    /// <summary>
    /// Runs the hooks after a write on the row of an entity, in order
    /// </summary>
    /// <param name="action">The write</param>
    /// <param name="entity">The entity</param>
    /// <param name="changes">The columns written with their old and new values</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    private async Task RunHooksAsync(CrudderAction action, TEntity entity, IReadOnlyList<ColumnChange> changes, CancellationToken cancellationToken)
    {
        if (Hooks.Count == 0) return;

        //do agli hook i valori della chiave senza il cast con cui vanno nel database, che è un'espressione e non un valore
        object?[] keyValues = [.. GetPrimaryKeyValues(entity).Select(value => value is DbValueExpression { Expression: ValueExpression converted } ? converted.Value : value)];
        CrudderChange change = new(action, Table, entity, keyValues, changes);
        foreach (ICrudderHook hook in Hooks)
        {
            await hook.OnWrittenAsync(change, Session, cancellationToken);
        }
    }

    /// <summary>
    /// Reads the row of an entity by primary key, with every mapped column and without the joins of the crudder
    /// </summary>
    /// <param name="entity">The entity, whose primary key is set</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <param name="caller">The public method, filled in by the compiler, used for the tag</param>
    /// <returns>The entity read, or null if the row does not exist</returns>
    private async Task<TEntity?> GetStoredEntityAsync(TEntity entity, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
    {
        SelectQuery selectQuery = new SelectQuery().Select([.. Table.Columns.Cast<ISqlExpression>()]).From(Table).Where(CreatePrimaryKeyFilter(GetPrimaryKeyValues(entity)));
        return (await ReadRowsAsync(AddCallerTag(selectQuery, caller), cancellationToken)).FirstOrDefault();
    }

    /// <summary>
    /// Runs a query and reads its rows as entities, with the function created by <see cref="CreateRowReader"/> on the first row
    /// </summary>
    /// <param name="query">The query</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities</returns>
    internal Task<List<TEntity>> ReadRowsAsync(IQuery query, CancellationToken cancellationToken)
    {
        Func<DbDataReader, TEntity>? read = null;
        return Session.GetRowsAsync(query, reader => (read ??= CreateRowReader(reader))(reader), cancellationToken);
    }

    /// <summary>
    /// Reads the remaining rows of the current result of a reader as entities, with the function created by <see cref="CreateRowReader"/> on the first row
    /// </summary>
    /// <param name="reader">The reader, positioned before the first row of the result</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities</returns>
    internal async Task<List<TEntity>> ReadRowsAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        List<TEntity> entities = [];
        Func<DbDataReader, TEntity>? read = null;
        while (await reader.ReadAsync(cancellationToken))
        {
            //creo la funzione sulla prima riga, quando il lettore conosce le colonne del risultato
            read ??= CreateRowReader(reader);
            entities.Add(read(reader));
        }
        return entities;
    }

    /// <summary>
    /// Creates a select from the table with the joins and the conditions, without columns
    /// </summary>
    /// <param name="where">The conditions</param>
    /// <returns>The select</returns>
    private SelectQuery CreateJoinedSelect(PredicateCollection where)
    {
        SelectQuery selectQuery = new SelectQuery().From(Table).Where(where);
        foreach (RelatedTable join in _joins)
        {
            selectQuery.Join(join.JoinType, join.Table, join.On);
        }
        return selectQuery;
    }

    /// <summary>
    /// Creates the conditions that find a row by primary key
    /// </summary>
    /// <param name="keyValues">The key values, in the order of the primary key of the table map</param>
    /// <returns>The conditions</returns>
    /// <exception cref="ArgumentException">Thrown when the number of values differs from the number of key columns</exception>
    private PredicateCollection CreatePrimaryKeyFilter(object?[] keyValues)
    {
        if (keyValues.Length != Table.PrimaryKey.Count) throw new ArgumentException($"The primary key has {Table.PrimaryKey.Count} columns", nameof(keyValues));
        PredicateCollection where = new();
        for (int i = 0; i < keyValues.Length; i++)
        {
            //scrivo la colonna con il suo nome qualificato, come la scrive la mappa: i valori della chiave sono già quelli del database
            where.AddComparison($"{Table.PrimaryKey[i].OwningTable.ReferenceName}.{Table.PrimaryKey[i].Name}", keyValues[i]);
        }
        return where;
    }
}
