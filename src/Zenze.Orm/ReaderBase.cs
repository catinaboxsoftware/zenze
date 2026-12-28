using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;
using Zenze.Orm.Joins;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.Orm;

/// <summary>
/// Provides the base class of what reads the rows of a table or of a view through a database session: the generated readers of the views, which only read, and the crudders (<see cref="CrudderBase{TSelf, TTableMap, TEntity}"/>), which also write.
/// Every query is tagged with the class and the method that ran it (e.g. <c>/* UsersCrudder.SelectWhereAsync */</c>), so a DBA can find it in the logs.
/// It is meant to be created for one use (see <see cref="CrudderFactory"/>) and then dropped: it keeps the joins added with <see cref="JoinTableMap(TableMapBase, ColumnMapBase, ColumnMapBase, JoinType)"/>,
/// used by every following read it builds (not by the queries passed to <see cref="SelectQueryAsync"/>, written by the caller), so it must not be shared.
/// A view has no primary key, so its rows have the order of <c>orderBy</c> alone and each is counted once by all its columns
/// </summary>
/// <typeparam name="TSelf">The class itself, so that the methods that add joins return it with its generated members</typeparam>
/// <typeparam name="TTableMap">The map of the table or view</typeparam>
/// <typeparam name="TEntity">The class of the rows</typeparam>
/// <param name="session">The database session, with the dialect that builds the queries</param>
/// <param name="table">The map of the table or view, with its alias and schema</param>
/// <param name="tableMapFactory">The shared factory for related table maps and schema resolution</param>
/// <exception cref="ArgumentNullException">Thrown when the map is null</exception>
public abstract class ReaderBase<TSelf, TTableMap, TEntity>(QuerySession session, TTableMap table, TableMapFactory tableMapFactory)
    where TSelf : ReaderBase<TSelf, TTableMap, TEntity>
    where TTableMap : TableMapBase, ITableMap<TTableMap>
    where TEntity : class
{
    /// <summary>
    /// Holds the joined tables, in the order they were added
    /// </summary>
    private readonly List<RelatedTable> _joins = [];

    /// <summary>
    /// Gets whether joins were added, which the writes do not use
    /// </summary>
    private protected bool HasJoins => _joins.Count > 0;

    /// <summary>
    /// Gets the database session
    /// </summary>
    protected QuerySession Session { get; } = session;

    /// <summary>
    /// Gets the shared factory for maps created by relationship reads
    /// </summary>
    protected TableMapFactory TableMapFactory { get; } = tableMapFactory;

    /// <summary>
    /// Gets the map of the table, to build the conditions of <see cref="SelectWhereAsync"/> and the other reads and writes with conditions
    /// </summary>
    public TTableMap Table { get; } = table is null ? throw new ArgumentNullException(nameof(table)) : table;

    /// <summary>
    /// Gets or sets whether the queries are tagged with the crudder and the method that ran them
    /// </summary>
    public bool TagQueries { get; set; } = true;

    /// <summary>
    /// Holds whether the queries of the reader are prepared, or null for the choice of the session
    /// </summary>
    private bool? _prepared;

    /// <summary>
    /// Gets whether the crudder prepares its commands on the server: true or false by its choice, null when it leaves the choice to the session (<see cref="IDbSession.PrepareCommands"/>)
    /// </summary>
    /// <returns>The choice of the crudder, or null</returns>
    public bool? GetPrepared() => _prepared;

    /// <summary>
    /// Sets whether the crudder prepares its commands on the server, for every query it builds from now on, its own batches included (e.g. the insert with the reading back of the row).
    /// A query passed by the caller (<see cref="SelectQueryAsync"/>) keeps its own choice when it has one; a bulk writer of the caller builds its own commands, and a <see cref="CrudderBatch"/> is one command for more crudders, so both follow the session.
    /// </summary>
    /// <param name="prepared">True to prepare, false not to, null to leave the choice to the session again</param>
    /// <returns>The crudder</returns>
    public TSelf SetPrepared(bool? prepared)
    {
        _prepared = prepared;
        return (TSelf)this;
    }

    /// <summary>
    /// Creates the function that reads the rows of a result as entities. It is called once, on the first row, and finds the ordinals of the columns by name:
    /// the rows are then read by ordinal with the typed getters, so they cost no lookup each, and a column is never read in place of another whatever its position in the query
    /// </summary>
    /// <param name="reader">The reader of the result, positioned on the first row</param>
    /// <returns>The function that reads the current row</returns>
    protected internal abstract Func<DbDataReader, TEntity> CreateRowReader(DbDataReader reader);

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
    public TSelf JoinTableMap(TableMapBase table, ColumnMapBase column, ColumnMapBase relatedColumn, JoinType joinType = JoinType.Inner) => JoinTableMap(table, [(column, relatedColumn)], joinType);

    /// <summary>
    /// Adds a join on more pairs of columns (a composite key), as <see cref="JoinTableMap(TableMapBase, ColumnMapBase, ColumnMapBase, JoinType)"/>
    /// </summary>
    /// <param name="table">The joined table, with a name or alias not used yet by the crudder</param>
    /// <param name="columns">The pairs of joined columns, at least one: the column of the crudder table or of a table joined before, and the column of the joined table</param>
    /// <param name="joinType">The type of join, INNER by default</param>
    /// <returns>The crudder</returns>
    /// <exception cref="ArgumentException">Thrown when there are no columns, the name of the table is already used, or a column belongs to another table</exception>
    public TSelf JoinTableMap(TableMapBase table, IReadOnlyList<(ColumnMapBase Column, ColumnMapBase RelatedColumn)> columns, JoinType joinType = JoinType.Inner)
    {
        if (columns.Count == 0) throw new ArgumentException("At least one pair of columns is required", nameof(columns));
        PredicateCollection on = new();
        foreach ((ColumnMapBase column, ColumnMapBase relatedColumn) in columns)
        {
            if (!ReferenceEquals(relatedColumn.OwningTable, table)) throw new ArgumentException($"The column {relatedColumn.Name} does not belong to the joined table", nameof(columns));
            if (!ReferenceEquals(column.OwningTable, Table) && !_joins.Any(join => ReferenceEquals(join.Table, column.OwningTable))) throw new ArgumentException($"The column {column.Name} belongs neither to the table of the crudder nor to a table joined before", nameof(columns));
            on.AddRelation(relatedColumn, column);
        }
        return JoinTableMap(table, on, joinType);
    }

    /// <summary>
    /// Adds a join on a condition written by the caller (e.g. on a range of dates), as <see cref="JoinTableMap(TableMapBase, ColumnMapBase, ColumnMapBase, JoinType)"/>
    /// </summary>
    /// <param name="table">The joined table, with a name or alias not used yet by the crudder</param>
    /// <param name="on">The join condition, at least one, on the joined table, the crudder table and the tables joined before; it is kept, not copied, so later changes to it change the reads</param>
    /// <param name="joinType">The type of join, INNER by default; not CROSS, which has no condition</param>
    /// <returns>The crudder</returns>
    /// <exception cref="ArgumentException">Thrown when the condition is empty, the join is CROSS, or the name of the table is already used</exception>
    public TSelf JoinTableMap(TableMapBase table, PredicateCollection on, JoinType joinType = JoinType.Inner)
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
        SelectQuery existsQuery = CreateJoinedSelect(where).Select(Table.GetPrimaryKey().Count > 0 ? Table.GetPrimaryKey()[0] : SqlExpression.Int(1)).Limit(1);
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
    /// Reads all the rows of the table one at a time, without keeping them all in memory, as <see cref="SelectAllAsync"/> does. The query runs when the loop starts, and the session runs nothing else until the loop ends
    /// </summary>
    /// <param name="limit">The maximum number of rows, or null for all</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last order; null to order by primary key only</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities, to read with <c>await foreach</c></returns>
    public IAsyncEnumerable<TEntity> SelectStreamingAllAsync(long? limit = null, long? offset = null, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, CancellationToken cancellationToken = default) => ReadRowsStreamingAsync(CreateSelectQuery(null, false, limit, offset, orderBy), cancellationToken);

    /// <summary>
    /// Reads the rows matching the conditions one at a time, without keeping them all in memory, as <see cref="SelectWhereAsync"/> does. The query runs when the loop starts, and the session runs nothing else until the loop ends
    /// </summary>
    /// <param name="where">The conditions, on the columns of the table map and of the joined tables</param>
    /// <param name="limit">The maximum number of rows, or null for all</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="orderBy">The columns to order by, each with its direction, before the primary key, which stays as the last order; null to order by primary key only</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities, to read with <c>await foreach</c></returns>
    public IAsyncEnumerable<TEntity> SelectStreamingWhereAsync(PredicateCollection where, long? limit = null, long? offset = null, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy = null, CancellationToken cancellationToken = default) => ReadRowsStreamingAsync(CreateSelectQuery(where, false, limit, offset, orderBy), cancellationToken);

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
        SelectQuery selectQuery = CreateJoinedSelect(where ?? new PredicateCollection()).Select([.. Table.GetColumns().Cast<ISqlExpression>()]).Distinct(distinct).Limit(limit).Offset(offset);
        foreach ((ISqlExpression column, SortDirection direction) in orderBy ?? [])
        {
            selectQuery.OrderBy(column, direction);
        }

        //aggiungo la chiave come ultimo ordine, senza le colonne già usate per ordinare, che SQL Server non accetta due volte
        foreach (ColumnMapBase column in Table.GetPrimaryKey().Where(key => orderBy?.Any(item => ReferenceEquals(item.Column, key)) != true))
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
        //con una sola colonna di chiave conto i suoi valori distinti, altrimenti conto le righe di una select distinct
        if (Table.GetPrimaryKey().Count == 1) return Session.GetScalarAsync<long>(AddCallerTag(selectQuery.Select(SqlExpression.Count(Table.GetPrimaryKey()[0], distinct: true)), caller), cancellationToken);
        return Session.GetScalarAsync<long>(AddCallerTag(selectQuery.Select([.. (Table.GetPrimaryKey().Count > 0 ? Table.GetPrimaryKey() : Table.GetColumns()).Cast<ISqlExpression>()]).Distinct().CreateCountQuery(), caller), cancellationToken);
    }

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
    private protected Task<List<TEntity>> SelectRowsAsync(PredicateCollection where, bool distinct, long? limit, long? offset, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>? orderBy, LockMode? lockMode, LockWait lockWait, CancellationToken cancellationToken, [CallerMemberName] string caller = "")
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
    /// Reads the rows of a query as entities one at a time, with the function created by <see cref="CreateRowReader"/> on the first row
    /// </summary>
    /// <param name="query">The query</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The entities</returns>
    private IAsyncEnumerable<TEntity> ReadRowsStreamingAsync(IQuery query, CancellationToken cancellationToken)
    {
        Func<DbDataReader, TEntity>? read = null;
        return Session.GetRowsStreamingAsync(query, reader => (read ??= CreateRowReader(reader))(reader), cancellationToken);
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
}
