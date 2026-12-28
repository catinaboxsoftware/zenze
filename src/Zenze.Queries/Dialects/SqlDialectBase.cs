using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Dialects;

/// <summary>
/// Represents the syntax of a specific database (identifier quoting, literal formatting, parameter naming), with standard implementations that concrete dialects can override.
/// A dialect holds no per-query state, so a single instance can be shared and used concurrently.
/// The dialects of other databases, written in separate packages, derive from this class.
/// </summary>
public abstract class SqlDialectBase
{
    /// <summary>
    /// Gets the database the dialect writes SQL for; <see cref="DatabaseProvider.Other"/> for the standard dialect and for those of other packages that do not override it
    /// </summary>
    public virtual DatabaseProvider Provider => DatabaseProvider.Other;

    /// <summary>
    /// Quotes a single, unqualified identifier (e.g. "name" becomes "\"name\"" in ANSI SQL)
    /// </summary>
    /// <param name="identifier">The identifier to quote</param>
    /// <returns>The quoted identifier</returns>
    protected abstract string QuoteIdentifier(string identifier);

    /// <summary>
    /// Quotes a string literal, escaping its content
    /// </summary>
    /// <param name="value">The string to quote</param>
    /// <returns>The quoted string literal</returns>
    protected virtual string QuoteString(string value) => $"'{value.Replace("'", "''")}'";

    /// <summary>
    /// Wraps a table name, optionally qualified (e.g. "schema.table"), for use in a query
    /// </summary>
    /// <param name="tableName">The table name to wrap</param>
    /// <returns>The wrapped table name</returns>
    public virtual string WrapTableName(string tableName) => WrapQualifiedName(tableName);

    /// <summary>
    /// Wraps a column name, optionally qualified (e.g. "table.column"), for use in a query
    /// </summary>
    /// <param name="columnName">The column name to wrap</param>
    /// <returns>The wrapped column name</returns>
    public virtual string WrapColumnName(string columnName) => WrapQualifiedName(columnName);

    /// <summary>
    /// Wraps a column name qualified with its table as <see cref="WrapColumnName(string)"/> does for "table.column", keeping the result up to a limit
    /// </summary>
    /// <param name="tableName">The table name or alias</param>
    /// <param name="columnName">The column name</param>
    /// <returns>The wrapped column name</returns>
    public string WrapColumnName(string tableName, string columnName)
    {
        //tengo in cache il nome fino a un massimo, per non crescere senza limite
        if (_wrappedColumns.TryGetValue((tableName, columnName), out string? wrapped)) return wrapped;
        wrapped = WrapColumnName($"{tableName}.{columnName}");
        if (Volatile.Read(ref _wrappedColumnsCount) < MAX_WRAPPED_NAMES && _wrappedColumns.TryAdd((tableName, columnName), wrapped)) Interlocked.Increment(ref _wrappedColumnsCount);
        return wrapped;
    }

    /// <summary>
    /// Wraps an alias for use in a query
    /// </summary>
    /// <param name="alias">The alias to wrap</param>
    /// <returns>The wrapped alias</returns>
    public virtual string WrapAlias(string alias) => QuoteIdentifier(alias);

    /// <summary>
    /// Converts the value of a parameter before it is passed to the driver, when the database would store or compare the value as written by the driver
    /// differently from the other databases (e.g. SQLite, whose driver writes a decimal as text); it can return a <see cref="DbParameterValue"/> to give the parameter a type; by default the value is passed as it is
    /// </summary>
    /// <param name="value">The value of the parameter</param>
    /// <returns>The value passed to the driver</returns>
    public virtual object? ToParameterValue(object? value) => value;

    /// <summary>
    /// Gets whether a NULL is written as <c>NULL</c> in the query instead of as a parameter, for the databases that refuse a NULL parameter without a type on some columns (e.g. SQL Server on varbinary)
    /// </summary>
    public virtual bool WritesNullAsLiteral => false;

    /// <summary>
    /// Writes a column value, applying a database type conversion when required by the dialect
    /// </summary>
    /// <param name="ctx">The query build context</param>
    /// <param name="expression">The converted value to write</param>
    /// <param name="dbTypeName">The database type name without its schema, including any array suffix</param>
    /// <param name="dbTypeOwnerSchema">The schema of the database type, or null or empty for none</param>
    public virtual void AppendDbValue(QueryBuildContext ctx, ISqlExpression expression, string dbTypeName, string? dbTypeOwnerSchema) => expression.AppendQueryStub(ctx);

    /// <summary>
    /// Gets the name of the parameter with the given index (e.g. "@p0")
    /// </summary>
    /// <param name="index">The zero-based parameter index</param>
    /// <returns>The parameter name</returns>
    public virtual string GetParameterName(int index) => index < _defaultParameterNames.Length ? _defaultParameterNames[index] : $"@p{index}";

    /// <summary>
    /// Holds the default names of the first parameters, made once, since almost every query has fewer than this
    /// </summary>
    private static readonly string[] _defaultParameterNames = [.. Enumerable.Range(0, 32).Select(index => $"@p{index}")];

    /// <summary>
    /// Gets the keyword of a join type (e.g. "LEFT JOIN")
    /// </summary>
    /// <param name="joinType">The join type</param>
    /// <returns>The join keyword</returns>
    /// <exception cref="NotSupportedException">Thrown when the database does not support the join type</exception>
    public virtual string GetJoinKeyword(JoinType joinType) => joinType switch
    {
        JoinType.Inner => "INNER JOIN",
        JoinType.Left => "LEFT JOIN",
        JoinType.Right => "RIGHT JOIN",
        JoinType.Full => "FULL JOIN",
        JoinType.Cross => "CROSS JOIN",
        _ => throw new ArgumentOutOfRangeException(nameof(joinType), joinType, "Invalid join type")
    };

    /// <summary>
    /// Writes the paging clause at the end of a SELECT query (e.g. <c>LIMIT 10 OFFSET 20</c> or <c>OFFSET 20 ROWS FETCH NEXT 10 ROWS ONLY</c>).
    /// Called only when at least one of <paramref name="limit"/> and <paramref name="offset"/> is set.
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="limit">The maximum number of rows to return, or null for no limit</param>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <param name="hasOrderBy">Whether the query has an ORDER BY clause, which some databases require for paging (e.g. SQL Server)</param>
    /// <remarks>Standard SQL:2008 syntax: <c>OFFSET n ROWS</c> and <c>FETCH FIRST/NEXT n ROWS ONLY</c></remarks>
    public virtual void AppendPaging(QueryBuildContext ctx, long? limit, long? offset, bool hasOrderBy)
    {
        if (offset != null) ctx.Sql.Append(" OFFSET ").Append(offset.Value.ToString(CultureInfo.InvariantCulture)).Append(" ROWS");
        if (limit != null)
        {
            ctx.Sql.Append(offset != null ? " FETCH NEXT " : " FETCH FIRST ")
                .Append(limit.Value.ToString(CultureInfo.InvariantCulture)).Append(" ROWS ONLY");
        }
    }

    /// <summary>
    /// Writes the maximum number of rows right after the keyword of a SELECT, UPDATE or DELETE, followed by a space, for the databases that have it there (e.g. <c>TOP (10)</c> in SQL Server).
    /// Called only when the query has no rows to skip or the limit is zero, for a SELECT also when it has no combined queries, to which the limit would not apply, and for an UPDATE or a DELETE when it has no ORDER BY
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="limit">The maximum number of rows</param>
    /// <returns>True if the limit was written; false to write it at the end of the query with <see cref="AppendPaging"/></returns>
    public virtual bool AppendTop(QueryBuildContext ctx, long limit) => false;

    /// <summary>
    /// Writes the row locking clause at the end of a SELECT query (e.g. <c>FOR UPDATE</c>)
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="mode">The lock mode</param>
    /// <param name="wait">The behavior when the rows are already locked</param>
    /// <exception cref="NotSupportedException">Thrown when the database does not support the lock mode or wait behavior</exception>
    /// <remarks>Standard syntax: <c>FOR UPDATE</c> / <c>FOR SHARE</c>, optionally followed by <c>NOWAIT</c> or <c>SKIP LOCKED</c></remarks>
    public virtual void AppendLock(QueryBuildContext ctx, LockMode mode, LockWait wait)
    {
        ctx.Sql.Append(mode == LockMode.Update ? " FOR UPDATE" : " FOR SHARE");
        AppendLockWait(ctx, wait);
    }

    /// <summary>
    /// Writes what follows a table name and its alias: its hint and, for the databases that lock the rows with a hint on each table instead of a clause at the end (e.g. <c>WITH (UPDLOCK)</c> in SQL Server), the row lock of the query.
    /// A dialect that writes the lock here writes nothing in <see cref="AppendLock"/>
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="hint">The hint of the table, or null for none</param>
    /// <param name="rowLock">The row lock of the SELECT that reads the table, or null for none; always null for a subquery, whose rows are locked by its own query</param>
    public virtual void AppendTableHints(QueryBuildContext ctx, ITableHint? hint, RowLock? rowLock) => hint?.Append(ctx);

    /// <summary>
    /// Writes the NOWAIT / SKIP LOCKED option of a locking clause
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="wait">The behavior when the rows are already locked</param>
    protected static void AppendLockWait(QueryBuildContext ctx, LockWait wait)
    {
        if (wait == LockWait.NoWait) ctx.Sql.Append(" NOWAIT");
        else if (wait == LockWait.SkipLocked) ctx.Sql.Append(" SKIP LOCKED");
    }

    /// <summary>
    /// Writes the GROUP BY list with super-aggregate (subtotal and grand total) rows, after the GROUP BY keyword
    /// (e.g. <c>ROLLUP (a, b)</c> in standard SQL, <c>a, b WITH ROLLUP</c> in MySQL)
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="items">The GROUP BY items, at least one</param>
    /// <exception cref="NotSupportedException">Thrown when the database does not support ROLLUP</exception>
    /// <remarks>Standard SQL syntax: <c>ROLLUP (a, b)</c></remarks>
    public virtual void AppendRollup(QueryBuildContext ctx, IReadOnlyList<GroupByColumn> items)
    {
        ctx.Sql.Append("ROLLUP (");
        AppendList(ctx, items);
        ctx.Sql.Append(')');
    }

    /// <summary>
    /// Writes the GROUP BY list with super-aggregate rows for every combination of the items, after the GROUP BY keyword
    /// (e.g. <c>CUBE (a, b)</c>)
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="items">The GROUP BY items, at least one</param>
    /// <exception cref="NotSupportedException">Thrown when the database does not support CUBE</exception>
    /// <remarks>Standard SQL syntax: <c>CUBE (a, b)</c></remarks>
    public virtual void AppendCube(QueryBuildContext ctx, IReadOnlyList<GroupByColumn> items)
    {
        ctx.Sql.Append("CUBE (");
        AppendList(ctx, items);
        ctx.Sql.Append(')');
    }

    /// <summary>
    /// Writes grouping sets, after the GROUP BY keyword (e.g. <c>GROUPING SETS ((a, b), (a), ())</c>)
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="sets">The grouping sets, at least one; an empty set is the grand total</param>
    /// <exception cref="NotSupportedException">Thrown when the database does not support GROUPING SETS</exception>
    /// <remarks>Standard SQL syntax: <c>GROUPING SETS ((a, b), (a), ())</c></remarks>
    public virtual void AppendGroupingSets(QueryBuildContext ctx, IReadOnlyList<IReadOnlyList<GroupByColumn>> sets)
    {
        ctx.Sql.Append("GROUPING SETS (");
        for (int i = 0; i < sets.Count; i++)
        {
            if (i > 0) ctx.Sql.Append(", ");
            ctx.Sql.Append('(');
            AppendList(ctx, sets[i]);
            ctx.Sql.Append(')');
        }
        ctx.Sql.Append(')');
    }

    /// <summary>
    /// Writes a comma-separated list of query stubs
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="items">The query stubs to write</param>
    protected static void AppendList(QueryBuildContext ctx, IReadOnlyList<IQueryStub> items)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0) ctx.Sql.Append(", ");
            items[i].AppendQueryStub(ctx);
        }
    }

    /// <summary>
    /// Writes a whole INSERT, after its tags, for the databases whose form differs from the standard one (e.g. SQL Server, which writes OUTPUT before the rows and the upsert as a MERGE).
    /// A dialect that writes the INSERT is the only one that reads its modifiers and hints, so it must write them or refuse them
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="statement">The parts of the INSERT, already checked</param>
    /// <returns>True if the dialect wrote the INSERT, false to write it in the standard form</returns>
    public virtual bool AppendInsert(QueryBuildContext ctx, InsertStatement statement) => false;

    /// <summary>
    /// Writes the query whose rows an INSERT inserts (INSERT ... SELECT), right after the column list
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="source">The query of the rows</param>
    /// <param name="hasConflict">Whether the INSERT handles unique key conflicts, written after the query by <see cref="AppendInsertConflict"/></param>
    public virtual void AppendInsertSelect(QueryBuildContext ctx, IQuery source, bool hasConflict) => source.AppendQueryStub(ctx);

    /// <summary>
    /// Writes a modifier of a statement, followed by a space, right after the statement keyword and its hints (e.g. <c>IGNORE</c> in MySQL, <c>OR IGNORE</c> in SQLite),
    /// with the meaning the database gives it
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="kind">The statement of the query</param>
    /// <param name="modifier">The modifier</param>
    /// <returns>True if the modifier was written; false for a database without it for that statement, which refuses it, except for the <see cref="IgnoreModifier"/> of an INSERT, which skips the rows that conflict on a unique key with <c>ON CONFLICT DO NOTHING</c></returns>
    public virtual bool AppendModifier(QueryBuildContext ctx, QueryKind kind, IQueryModifier modifier) => false;

    /// <summary>
    /// Gets the text added to a statement on a table with triggers to read how many rows the statement itself wrote (e.g. <c>; SELECT @@ROWCOUNT</c> in SQL Server),
    /// for the databases whose driver also counts the rows written by the triggers; null for the others
    /// </summary>
    public virtual string? OwnRowCountSql => null;

    /// <summary>
    /// Gets whether the rows written by an UPDATE with a modifier that skips rows (e.g. <c>UPDATE IGNORE</c>) can be counted, with <see cref="GetSkippedRowCountAsync"/> when the driver counts the skipped rows too;
    /// the crudders refuse an UPDATE with such a modifier where they cannot count them
    /// </summary>
    public virtual bool CanCountIgnoredUpdates => true;

    /// <summary>
    /// Gets how many rows the last UPDATE written with a modifier that skips rows skipped but counted among the rows written, as a driver that counts the rows found does (e.g. MySqlConnector);
    /// by default none, since the other databases count only the rows they write
    /// </summary>
    /// <param name="session">The session that ran the UPDATE, on the same connection</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows skipped and counted</returns>
    public virtual Task<int> GetSkippedRowCountAsync(QuerySession session, CancellationToken cancellationToken = default) => Task.FromResult(0);

    /// <summary>
    /// Writes what an INSERT does on a unique key conflict, after the inserted rows
    /// (e.g. <c>ON CONFLICT (id) DO UPDATE SET email = EXCLUDED.email</c> in standard SQL, <c>AS new ON DUPLICATE KEY UPDATE email = new.email</c> in MySQL)
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="tableName">The table the rows are inserted into</param>
    /// <param name="conflict">The conflict handling</param>
    /// <param name="insertColumns">The inserted columns, at least one</param>
    /// <param name="fromSelect">Whether the rows come from a query (INSERT ... SELECT) instead of a VALUES list</param>
    /// <exception cref="NotSupportedException">Thrown when the database does not support the conflict handling</exception>
    /// <remarks>Standard SQL syntax, as in PostgreSQL: <c>ON CONFLICT (keys) DO UPDATE SET c = EXCLUDED.c</c> or <c>ON CONFLICT [(keys)] DO NOTHING</c></remarks>
    public virtual void AppendInsertConflict(QueryBuildContext ctx, string tableName, InsertConflict conflict, IReadOnlyList<string> insertColumns, bool fromSelect)
    {
        ctx.Sql.Append(" ON CONFLICT");
        if (conflict.KeyColumns.Count > 0) ctx.Sql.Append(" (").Append(string.Join(", ", conflict.KeyColumns.Select(WrapColumnName))).Append(')');
        if (conflict.UpdateColumns.Count == 0)
        {
            ctx.Sql.Append(" DO NOTHING");
            return;
        }

        //aggiorno ogni colonna con il valore della riga rifiutata, che lo standard espone come EXCLUDED
        if (conflict.KeyColumns.Count == 0) throw new NotSupportedException("Standard SQL requires the key columns of the conflict to update the existing row");
        ctx.Sql.Append(" DO UPDATE SET ").Append(string.Join(", ", conflict.UpdateColumns.Select(column => $"{WrapColumnName(column)} = EXCLUDED.{WrapColumnName(column)}")));
    }

    /// <summary>
    /// Gets whether UPDATE and DELETE can change rows of joined tables (e.g. <c>UPDATE a INNER JOIN b ON ... SET ...</c>)
    /// </summary>
    /// <remarks>Standard SQL has no joins in UPDATE and DELETE: use a subquery in WHERE (EXISTS or IN) instead</remarks>
    public virtual bool CanJoinInUpdateAndDelete => false;

    /// <summary>
    /// Gets whether UPDATE and DELETE accept the alias, the hint and the joins of their table right after the keyword (<c>UPDATE orders AS o SET ...</c>);
    /// when they do not (e.g. SQL Server) the keyword is followed by the alias alone and the tables are written in a FROM clause (<c>UPDATE o SET ... FROM orders AS o</c>)
    /// </summary>
    public virtual bool CanAliasUpdateAndDelete => true;

    /// <summary>
    /// Gets whether UPDATE and DELETE accept ORDER BY and LIMIT, to change only the first rows
    /// </summary>
    /// <remarks>Standard SQL has no ORDER BY and LIMIT in UPDATE and DELETE</remarks>
    public virtual bool CanLimitUpdateAndDelete => false;

    /// <summary>
    /// Gets whether a backslash escapes the next character in the string literals of the database (e.g. MySQL with the default sql_mode),
    /// used to read the SQL text when it is written with <see cref="QueryFormat.Indented"/>
    /// </summary>
    public virtual bool HasBackslashEscapes => false;

    /// <summary>
    /// Gets whether identifiers are quoted in square brackets (e.g. <c>[name]</c> in SQL Server), used to read the SQL text when it is written with <see cref="QueryFormat.Indented"/>
    /// </summary>
    public virtual bool HasBracketIdentifiers => false;

    /// <summary>
    /// Gets the maximum number of parameters of a single command, used to split large inserts into more commands
    /// </summary>
    /// <remarks>A conservative default, below the limit of SQL Server (fewer than 2100 parameters); dialects of databases with a higher limit override it</remarks>
    public virtual int MaxParameterCount => 2000;

    /// <summary>
    /// Gets the statement that sets how long the transaction just begun waits for a lock held by another one, run on its connection.
    /// The databases apply the wait as they do, for each wait of a lock and not for the whole transaction
    /// </summary>
    /// <param name="milliseconds">The wait in milliseconds, at least 1 and at most <see cref="int.MaxValue"/>, or <see cref="TransactionOptions.INFINITE_LOCK_WAIT"/> to wait without a limit</param>
    /// <returns>The statement</returns>
    /// <exception cref="NotSupportedException">Thrown when the database has no wait to set (by default)</exception>
    public virtual string GetLockWaitTimeoutSql(uint milliseconds) => throw new NotSupportedException($"The {Provider} provider cannot set how long a transaction waits for a lock");

    /// <summary>
    /// Gets the statement that puts back the wait for a lock set by <see cref="GetLockWaitTimeoutSql"/> when the transaction is over, on the same connection, or null when the database does it by itself
    /// </summary>
    /// <returns>The statement, or null</returns>
    public virtual string? GetLockWaitTimeoutRestoreSql() => null;

    /// <summary>
    /// Gets the query that reads how many rows the statement before it wrote, for the drivers that do not count the rows of each statement of a batch, or null when they do
    /// </summary>
    /// <returns>The query, or null when the count of each command of the batch is used</returns>
    public virtual string? GetAffectedRowsSql() => null;

    /// <summary>
    /// Gets the maximum number of rows of the VALUES list of a single INSERT, used with <see cref="MaxParameterCount"/> to split large inserts into more commands; by default there is no limit
    /// </summary>
    public virtual int MaxInsertRowCount => int.MaxValue;

    /// <summary>
    /// Gets whether an INSERT can return columns of the inserted rows with RETURNING; when it cannot, the generated key is read with <see cref="GetLastInsertId"/>
    /// </summary>
    public virtual bool CanReturn => true;

    /// <summary>
    /// Writes the RETURNING clause of an INSERT
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="columnNames">The returned column names</param>
    /// <exception cref="NotSupportedException">Thrown when the database has no RETURNING (<see cref="CanReturn"/> is false)</exception>
    /// <remarks>The syntax of PostgreSQL, MariaDB and SQLite: <c>RETURNING a, b</c></remarks>
    public virtual void AppendReturning(QueryBuildContext ctx, IReadOnlyList<string> columnNames) => ctx.Sql.Append(" RETURNING ").Append(string.Join(", ", columnNames.Select(WrapColumnName)));

    /// <summary>
    /// Gets the expression that reads the key generated by the last INSERT on the connection, for the databases without RETURNING (e.g. <c>LAST_INSERT_ID()</c> in MySQL)
    /// </summary>
    /// <returns>The expression, to select without FROM</returns>
    /// <exception cref="NotSupportedException">Thrown by the dialects of databases that read the key only with RETURNING</exception>
    public virtual ISqlExpression GetLastInsertId() => throw new NotSupportedException($"{GetType().Name} returns the generated key with RETURNING");

    /// <summary>
    /// Writes the optimizer hints of a query, right after the statement keyword: SELECT, INSERT, UPDATE or DELETE (e.g. <c>/*+ MAX_EXECUTION_TIME(1000) */ </c>, with a trailing space)
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="hints">The optimizer hints, at least one</param>
    /// <exception cref="NotSupportedException">Thrown when the database does not support optimizer hints</exception>
    /// <remarks>Standard SQL has no optimizer hints: dialects supporting them must override this method</remarks>
    public virtual void AppendOptimizerHints(QueryBuildContext ctx, IReadOnlyList<OptimizerHint> hints) => throw new NotSupportedException($"{GetType().Name} does not support optimizer hints");

    /// <summary>
    /// Gets the keyword starting a WITH clause (e.g. "WITH" or "WITH RECURSIVE")
    /// </summary>
    /// <param name="recursive">Whether at least one common table expression is recursive</param>
    /// <returns>The keyword</returns>
    public virtual string GetWithKeyword(bool recursive) => recursive ? "WITH RECURSIVE" : "WITH";

    /// <summary>
    /// Gets whether a query inside another one can have its own WITH clause; a query with one is refused where it cannot (e.g. SQL Server)
    /// </summary>
    public virtual bool CanNestWith => true;

    /// <summary>
    /// Gets whether a query inside another one can have an ORDER BY without a limit; where it cannot (e.g. SQL Server) the paging clause is written too, without skipping rows
    /// </summary>
    public virtual bool CanSortSubqueries => true;

    /// <summary>
    /// Writes a query combined with a set operation, after its keyword (e.g. <c>(SELECT ...)</c>): it keeps its own ORDER BY and LIMIT,
    /// while those of the first query apply to the combined result
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="query">The combined query</param>
    public virtual void AppendCombinedQuery(QueryBuildContext ctx, IQuery query)
    {
        ctx.Sql.Append('(');
        query.AppendQueryStub(ctx);
        ctx.Sql.Append(')');
    }

    /// <summary>
    /// Gets the keyword of a set operation (e.g. "UNION ALL", "INTERSECT", "EXCEPT")
    /// </summary>
    /// <param name="operation">The set operation</param>
    /// <param name="all">Whether duplicate rows are kept (ALL)</param>
    /// <returns>The keyword</returns>
    /// <exception cref="NotSupportedException">Thrown when the database does not support the operation</exception>
    public virtual string GetSetOperationKeyword(SetOperation operation, bool all) => (operation switch
    {
        SetOperation.Union => "UNION",
        SetOperation.Intersect => "INTERSECT",
        SetOperation.Except => "EXCEPT",
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Invalid set operation")
    }) + (all ? " ALL" : "");

    /// <summary>
    /// Gets the name the database gives to a portable type in <c>CAST(x AS type)</c>: the standard names are those of PostgreSQL
    /// </summary>
    /// <param name="type">The portable type</param>
    /// <returns>The type name</returns>
    protected virtual string GetCastTypeName(SqlDataType type) => type switch
    {
        SqlDataType.Text => "text",
        SqlDataType.Integer => "bigint",
        SqlDataType.Decimal => "numeric",
        SqlDataType.Date => "date",
        SqlDataType.DateTime => "timestamp",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Invalid type")
    };

    /// <summary>
    /// Writes the conversion of an expression to a portable type, as <c>CAST(x AS type)</c> with the name of <see cref="GetCastTypeName"/>
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="expression">The expression to convert</param>
    /// <param name="type">The portable target type</param>
    public virtual void AppendCast(QueryBuildContext ctx, ISqlExpression expression, SqlDataType type)
    {
        ctx.Sql.Append("CAST(");
        expression.AppendQueryStub(ctx);
        ctx.Sql.Append(" AS ").Append(GetCastTypeName(type)).Append(')');
    }

    /// <summary>
    /// Writes a function in the syntax of the database, when it differs from the standard form <c>NAME(arg1, arg2, ...)</c>
    /// (e.g. <see cref="SqlFunctionNames.CONCAT"/> as <c>a || b</c> or <c>CONCAT(a, b)</c>).
    /// The function name is compared ignoring case.
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="function">The function to write</param>
    /// <returns>True if the dialect wrote the function, false to write it in the standard form</returns>
    /// <remarks>Standard SQL syntax:
    /// <list type="bullet">
    /// <item><see cref="SqlFunctionNames.YEAR"/>, <see cref="SqlFunctionNames.MONTH"/>, <see cref="SqlFunctionNames.DAY"/>, <see cref="SqlFunctionNames.HOUR"/>, <see cref="SqlFunctionNames.MINUTE"/>, <see cref="SqlFunctionNames.SECOND"/>: <c>CAST(EXTRACT(YEAR FROM x) AS integer)</c></item>
    /// <item><see cref="SqlFunctionNames.CONCAT"/>: <c>(a || b || ...)</c></item>
    /// <item><see cref="SqlFunctionNames.LENGTH"/>: <c>CHAR_LENGTH(x)</c></item>
    /// <item><see cref="SqlFunctionNames.SUBSTRING"/>: <c>SUBSTRING(x FROM start [FOR length])</c></item>
    /// <item><see cref="SqlFunctionNames.CURRENT_TIMESTAMP"/>, <see cref="SqlFunctionNames.CURRENT_DATE"/>: without parentheses</item>
    /// </list>
    /// Dialects overriding this method should call the base implementation for the functions they do not handle.</remarks>
    public virtual bool AppendFunction(QueryBuildContext ctx, FunctionExpression function)
    {
        var args = function.Arguments;
        switch (function.Name.ToUpperInvariant())
        {
            case SqlFunctionNames.CONCAT when args.Count > 0:
                ctx.Sql.Append('(');
                for (int i = 0; i < args.Count; i++)
                {
                    if (i > 0) ctx.Sql.Append(" || ");
                    args[i].AppendQueryStub(ctx);
                }
                ctx.Sql.Append(')');
                return true;
            case SqlFunctionNames.LENGTH:
                FunctionExpression.AppendCall(ctx, "CHAR_LENGTH", args);
                return true;
            case SqlFunctionNames.SUBSTRING when args.Count is 2 or 3:
                ctx.Sql.Append("SUBSTRING(");
                args[0].AppendQueryStub(ctx);
                ctx.Sql.Append(" FROM ");
                args[1].AppendQueryStub(ctx);
                if (args.Count == 3)
                {
                    ctx.Sql.Append(" FOR ");
                    args[2].AppendQueryStub(ctx);
                }
                ctx.Sql.Append(')');
                return true;
            case SqlFunctionNames.YEAR or SqlFunctionNames.MONTH or SqlFunctionNames.DAY or SqlFunctionNames.HOUR or SqlFunctionNames.MINUTE or SqlFunctionNames.SECOND when args.Count == 1:
                //scrivo la parte con EXTRACT, che restituisce un numerico: per i secondi tolgo la frazione prima di convertire
                string part = function.Name.ToUpperInvariant();
                ctx.Sql.Append(part == SqlFunctionNames.SECOND ? "CAST(FLOOR(EXTRACT(" : "CAST(EXTRACT(").Append(part).Append(" FROM ");
                args[0].AppendQueryStub(ctx);
                ctx.Sql.Append(part == SqlFunctionNames.SECOND ? ")) AS integer)" : ") AS integer)");
                return true;
            case SqlFunctionNames.CURRENT_TIMESTAMP or SqlFunctionNames.CURRENT_DATE when args.Count == 0:
                ctx.Sql.Append(function.Name.ToUpperInvariant());
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Formats a value as an SQL literal. Prefer parameters (<see cref="QueryBuildContext.AddParameter"/>): use this only when writing raw query stubs that cannot be parametrized.
    /// </summary>
    /// <param name="value">The value to format</param>
    /// <returns>The SQL literal</returns>
    public virtual string WrapValue(object? value) => value switch
    {
        null or DBNull => "NULL",
        bool b => b ? "TRUE" : "FALSE",
        string s => QuoteString(s),
        char c => QuoteString(c.ToString()),
        Guid g => QuoteString(g.ToString()),
        DateTime dt => QuoteString(dt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)),
        DateTimeOffset dto => QuoteString(dto.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture)),
        DateOnly d => QuoteString(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        TimeOnly t => QuoteString(t.ToString("HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)),
        Enum e => e.ToString("D"),
        sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal
            => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        _ => throw new NotSupportedException($"Values of type {value.GetType().Name} cannot be written as SQL literals: use a parameter instead")
    };

    /// <summary>
    /// Holds the most names kept in each cache of wrapped names, so that names built from user input cannot grow them without limit
    /// </summary>
    private const int MAX_WRAPPED_NAMES = 4096;

    /// <summary>
    /// Holds the names already wrapped, so that the same table and column are quoted once and not on every query
    /// </summary>
    private readonly ConcurrentDictionary<string, string> _wrappedNames = new();

    /// <summary>
    /// Holds the columns already wrapped with their table, for <see cref="WrapColumnName(string, string)"/>
    /// </summary>
    private readonly ConcurrentDictionary<(string Table, string Column), string> _wrappedColumns = new();

    /// <summary>
    /// Holds how many names are kept in <see cref="_wrappedNames"/>, counted apart because counting a concurrent dictionary takes all its locks
    /// </summary>
    private int _wrappedNamesCount;

    /// <summary>
    /// Holds how many columns are kept in <see cref="_wrappedColumns"/>, counted apart because counting a concurrent dictionary takes all its locks
    /// </summary>
    private int _wrappedColumnsCount;

    /// <summary>
    /// Quotes each part of a dot-separated name (e.g. "schema.table" or "table.column"), leaving "*" unquoted, and keeps the result up to a limit
    /// </summary>
    /// <param name="name">The name to wrap</param>
    /// <returns>The wrapped name</returns>
    protected string WrapQualifiedName(string name)
    {
        //tengo in cache il nome fino a un massimo, per non crescere senza limite
        if (_wrappedNames.TryGetValue(name, out string? wrapped)) return wrapped;
        wrapped = string.Join('.', name.Split('.').Select(part => part == "*" ? part : QuoteIdentifier(part)));
        if (Volatile.Read(ref _wrappedNamesCount) < MAX_WRAPPED_NAMES && _wrappedNames.TryAdd(name, wrapped)) Interlocked.Increment(ref _wrappedNamesCount);
        return wrapped;
    }
}
