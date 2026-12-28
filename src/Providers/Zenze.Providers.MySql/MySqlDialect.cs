using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;
using Zenze.Queries.Clauses;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.Providers.MySql;

/// <summary>
/// Implements the MySQL dialect: identifiers in backticks, backslash escaping in string literals. For MariaDB use <c>MariaDbDialect</c> (Zenze.Providers.MariaDb), which differs in the upsert and has RETURNING.
/// </summary>
public class MySqlDialect : SqlDialectBase
{
    /// <summary>
    /// Gets a shared instance of the dialect
    /// </summary>
    public static MySqlDialect Instance { get; } = new();

    /// <inheritdoc />
    public override DatabaseProvider Provider => DatabaseProvider.MySql;

    /// <inheritdoc />
    protected override string QuoteIdentifier(string identifier) => $"`{identifier.Replace("`", "``")}`";

    /// <inheritdoc />
    /// <remarks>Assumes the default sql_mode, where the backslash is an escape character (i.e. NO_BACKSLASH_ESCAPES is not set)</remarks>
    protected override string QuoteString(string value) => $"'{value.Replace("\\", "\\\\").Replace("'", "''")}'";

    /// <inheritdoc />
    /// <remarks>MySQL and MariaDB write <c>IGNORE</c> after INSERT, UPDATE and DELETE: the rows that conflict on a unique key or break a foreign key or a CHECK are skipped, and other errors
    /// (e.g. a value too long, a missing NOT NULL value) become warnings, with the value adjusted by the database; the rows written are counted</remarks>
    public override bool AppendModifier(QueryBuildContext ctx, QueryKind kind, IQueryModifier modifier)
    {
        if (modifier is IgnoreModifier && kind is QueryKind.Insert or QueryKind.Update or QueryKind.Delete)
        {
            ctx.Sql.Append("IGNORE ");
            return true;
        }
        return base.AppendModifier(ctx, kind, modifier);
    }

    /// <summary>
    /// Holds the codes of the warnings with which MySQL skips a row of an UPDATE IGNORE: duplicate key (1022, 1062, 1586), foreign key (1451, 1452), CHECK constraint (3819)
    /// </summary>
    private static readonly HashSet<int> _skippedRowWarnings = [1022, 1062, 1586, 1451, 1452, 3819];

    /// <inheritdoc />
    /// <remarks>MySqlConnector counts the rows found, so a row skipped by UPDATE IGNORE is counted: the skipped rows are the warnings of the last statement
    /// with which MySQL skips a row (duplicate key, foreign key, CHECK), not those of a value adjusted in a row that is written</remarks>
    public override async Task<int> GetSkippedRowCountAsync(QuerySession session, CancellationToken cancellationToken = default)
    {
        List<int> codes = await session.GetRowsAsync("SHOW WARNINGS", reader => Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture), null, cancellationToken);
        return codes.Count(_skippedRowWarnings.Contains);
    }

    /// <inheritdoc />
    /// <remarks>True, as <see cref="QuoteString"/> assumes: the default sql_mode, without NO_BACKSLASH_ESCAPES</remarks>
    public override bool HasBackslashEscapes => true;

    /// <inheritdoc />
    /// <remarks>MySQL does not support FULL JOIN: emulate it with a UNION of a LEFT JOIN and a RIGHT JOIN</remarks>
    public override string GetJoinKeyword(JoinType joinType) => joinType == JoinType.Full ? throw new NotSupportedException("MySQL does not support FULL JOIN: use a UNION of a LEFT JOIN and a RIGHT JOIN instead") : base.GetJoinKeyword(joinType);

    /// <inheritdoc />
    /// <remarks>A shared lock without NOWAIT / SKIP LOCKED is written as <c>LOCK IN SHARE MODE</c>, supported by both MySQL and MariaDB.
    /// NOWAIT and SKIP LOCKED require MySQL 8.0; MariaDB writes them after LOCK IN SHARE MODE (see <c>MariaDbDialect</c> (Zenze.Providers.MariaDb)).</remarks>
    public override void AppendLock(QueryBuildContext ctx, LockMode mode, LockWait wait)
    {
        if (mode == LockMode.Share && wait == LockWait.Wait) ctx.Sql.Append(" LOCK IN SHARE MODE");
        else base.AppendLock(ctx, mode, wait);
    }

    /// <inheritdoc />
    /// <remarks>MySQL syntax: <c>a, b WITH ROLLUP</c> (MySQL does not support <c>ROLLUP (a, b)</c>).
    /// ORDER BY together with WITH ROLLUP requires MySQL 8.0.12.</remarks>
    public override void AppendRollup(QueryBuildContext ctx, IReadOnlyList<GroupByColumn> items)
    {
        AppendList(ctx, items);
        ctx.Sql.Append(" WITH ROLLUP");
    }

    /// <inheritdoc />
    /// <remarks>MySQL does not support CUBE</remarks>
    public override void AppendCube(QueryBuildContext ctx, IReadOnlyList<GroupByColumn> items) => throw new NotSupportedException("MySQL does not support CUBE: use WITH ROLLUP, or a UNION ALL of GROUP BY queries");

    /// <inheritdoc />
    /// <remarks>MySQL does not support GROUPING SETS</remarks>
    public override void AppendGroupingSets(QueryBuildContext ctx, IReadOnlyList<IReadOnlyList<GroupByColumn>> sets) => throw new NotSupportedException("MySQL does not support GROUPING SETS: use WITH ROLLUP, or a UNION ALL of GROUP BY queries");

    /// <summary>
    /// Holds the alias of the inserted row, used to read the new values in ON DUPLICATE KEY UPDATE
    /// </summary>
    private const string NEW_ROW_ALIAS = "new";

    /// <inheritdoc />
    /// <remarks>MySQL syntax: <c>AS new ON DUPLICATE KEY UPDATE c = new.c</c> (row alias, MySQL 8.0.19; <c>VALUES(c)</c> is deprecated).
    /// To keep the existing row, the first inserted column is set to itself, which ignores only duplicate keys: unlike INSERT IGNORE,
    /// other errors (e.g. values too long) are still raised. The key columns are not used: MySQL checks every unique key.
    /// The no-op is qualified with the target table, so it is not ambiguous with the columns of an INSERT ... SELECT source query;
    /// a source query reading the target table itself must give it an alias.
    /// The row alias is not supported by MariaDB, which needs VALUES(c): <c>MariaDbDialect</c> (Zenze.Providers.MariaDb) writes it that way.</remarks>
    public override void AppendInsertConflict(QueryBuildContext ctx, string tableName, InsertConflict conflict, IReadOnlyList<string> insertColumns, bool fromSelect)
    {
        //se non aggiorno colonne lascio la riga esistente assegnando a sé stessa la prima colonna inserita, qualificata con la tabella, perché con INSERT ... SELECT il nome potrebbe essere ambiguo con una colonna della query
        if (conflict.UpdateColumns.Count == 0)
        {
            string column = WrapColumnName($"{tableName}.{insertColumns[0]}");
            ctx.Sql.Append(" ON DUPLICATE KEY UPDATE ").Append(column).Append(" = ").Append(column);
            return;
        }

        //altrimenti leggo i nuovi valori dall'alias di riga, che MySQL ammette solo dopo VALUES
        if (fromSelect) throw new NotSupportedException("MySQL supports the row alias of ON DUPLICATE KEY UPDATE only with VALUES: insert the rows with Values instead of Select");
        string alias = QuoteIdentifier(NEW_ROW_ALIAS);
        ctx.Sql.Append(" AS ").Append(alias).Append(" ON DUPLICATE KEY UPDATE ")
            .Append(string.Join(", ", conflict.UpdateColumns.Select(column => $"{WrapColumnName(column)} = {alias}.{WrapColumnName(column)}")));
    }

    /// <inheritdoc />
    /// <remarks>MySQL syntax: <c>UPDATE a INNER JOIN b ON ... SET ...</c> and <c>DELETE a FROM a INNER JOIN b ON ...</c></remarks>
    public override bool CanJoinInUpdateAndDelete => true;

    /// <inheritdoc />
    /// <remarks>MySQL accepts ORDER BY and LIMIT only in single-table UPDATE and DELETE</remarks>
    public override bool CanLimitUpdateAndDelete => true;

    /// <inheritdoc />
    /// <remarks>MySQL accepts up to 65,535 placeholders in a prepared statement</remarks>
    public override int MaxParameterCount => 65535;

    /// <inheritdoc />
    /// <remarks>MySQL waits for a row lock for a number of seconds (<c>innodb_lock_wait_timeout</c>, at most 1,073,741,824): the wait is rounded up to whole seconds, and the limit stands for waiting without one</remarks>
    public override string GetLockWaitTimeoutSql(uint milliseconds) => $"SET SESSION innodb_lock_wait_timeout = {(milliseconds == TransactionOptions.INFINITE_LOCK_WAIT ? 1073741824 : (milliseconds + 999) / 1000)}";

    /// <inheritdoc />
    public override string? GetLockWaitTimeoutRestoreSql() => "SET SESSION innodb_lock_wait_timeout = DEFAULT";

    /// <inheritdoc />
    /// <remarks>MySqlConnector gives the rows written by the whole batch, not by each command, so each statement is followed by a read of its count</remarks>
    public override string? GetAffectedRowsSql() => "SELECT ROW_COUNT()";

    /// <inheritdoc />
    /// <remarks>MySQL has no RETURNING: the generated key is read with <see cref="GetLastInsertId"/></remarks>
    public override bool CanReturn => false;

    /// <inheritdoc />
    public override void AppendReturning(QueryBuildContext ctx, IReadOnlyList<string> columnNames) => throw new NotSupportedException("MySQL has no RETURNING: read the generated key with SELECT LAST_INSERT_ID() on the same connection");

    /// <inheritdoc />
    /// <remarks><c>LAST_INSERT_ID()</c> is the first key generated by the last INSERT on this connection, so other connections do not change it.
    /// When the row takes the ON DUPLICATE KEY UPDATE path, no key is generated and the value is not the key of the existing row.</remarks>
    public override ISqlExpression GetLastInsertId() => SqlExpression.Func("LAST_INSERT_ID");

    /// <inheritdoc />
    /// <remarks>MySQL syntax: <c>/*+ hint1 hint2 */</c> right after SELECT, INSERT, UPDATE or DELETE (MySQL 5.7+; most hints require 8.0)</remarks>
    public override void AppendOptimizerHints(QueryBuildContext ctx, IReadOnlyList<OptimizerHint> hints) => ctx.Sql.Append("/*+ ").Append(string.Join(' ', hints)).Append(" */ ");

    /// <inheritdoc />
    protected override string GetCastTypeName(SqlDataType type) => type switch
    {
        SqlDataType.Text => "CHAR",
        SqlDataType.Integer => "SIGNED",
        SqlDataType.Decimal => "DECIMAL(65, 30)",
        SqlDataType.Date => "DATE",
        SqlDataType.DateTime => "DATETIME",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Invalid type")
    };

    /// <inheritdoc />
    /// <remarks>MySQL writes <see cref="SqlFunctionNames.CONCAT"/> and <see cref="SqlFunctionNames.SUBSTRING"/> as plain function calls
    /// (<c>CONCAT(a, b)</c>, <c>SUBSTRING(x, start, length)</c>): with the default sql_mode, <c>||</c> is a logical OR in MySQL;
    /// the parts of a date are the functions <c>YEAR(x)</c>, <c>MONTH(x)</c>, <c>DAY(x)</c>, <c>HOUR(x)</c>, <c>MINUTE(x)</c> and <c>SECOND(x)</c></remarks>
    public override bool AppendFunction(QueryBuildContext ctx, FunctionExpression function)
        => function.Name.ToUpperInvariant() switch
        {
            SqlFunctionNames.CONCAT or SqlFunctionNames.SUBSTRING or SqlFunctionNames.YEAR or SqlFunctionNames.MONTH or SqlFunctionNames.DAY or SqlFunctionNames.HOUR or SqlFunctionNames.MINUTE or SqlFunctionNames.SECOND => false,
            _ => base.AppendFunction(ctx, function)
        };

    /// <summary>
    /// Holds the maximum value accepted by LIMIT, used to express "no limit" when only an offset is set (MySQL does not allow OFFSET without LIMIT)
    /// </summary>
    private const string NO_LIMIT = "18446744073709551615";

    /// <inheritdoc />
    /// <remarks>MySQL syntax: <c>LIMIT n OFFSET m</c></remarks>
    public override void AppendPaging(QueryBuildContext ctx, long? limit, long? offset, bool hasOrderBy)
    {
        ctx.Sql.Append(" LIMIT ").Append(limit?.ToString(CultureInfo.InvariantCulture) ?? NO_LIMIT);
        if (offset != null) ctx.Sql.Append(" OFFSET ").Append(offset.Value.ToString(CultureInfo.InvariantCulture));
    }
}
