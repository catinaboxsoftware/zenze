using System;
using System.Collections.Generic;
using System.Linq;
using Zenze.Ado;
using Zenze.Providers.MySql;
using Zenze.Queries.Clauses;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Providers.MariaDb;

/// <summary>
/// Implements the MariaDB dialect: the MySQL dialect with the differences of MariaDB, the upsert with <c>VALUES(c)</c> instead of the row alias,
/// and RETURNING on INSERT (MariaDB 10.5), so the crudders read the inserted row in the same statement.
/// MySQL optimizer hints are written as in MySQL: MariaDB before 12 reads them as comments and ignores them.
/// MariaDB has no GROUPING() function, CUBE or GROUPING SETS: the dialect refuses them, as the MySQL dialect refuses CUBE and GROUPING SETS.
/// </summary>
public sealed class MariaDbDialect : MySqlDialect
{
    /// <summary>
    /// Gets a shared instance of the dialect
    /// </summary>
    public static new MariaDbDialect Instance { get; } = new();

    /// <inheritdoc />
    public override DatabaseProvider Provider => DatabaseProvider.MariaDb;

    /// <inheritdoc />
    /// <remarks>MariaDB syntax: <c>ON DUPLICATE KEY UPDATE c = VALUES(c)</c>, which MariaDB accepts also after INSERT ... SELECT.
    /// To keep the existing row, the first inserted column is set to itself, as in MySQL.</remarks>
    public override void AppendInsertConflict(QueryBuildContext ctx, string tableName, InsertConflict conflict, IReadOnlyList<string> insertColumns, bool fromSelect)
    {
        if (conflict.UpdateColumns.Count == 0)
        {
            base.AppendInsertConflict(ctx, tableName, conflict, insertColumns, fromSelect);
            return;
        }
        ctx.Sql.Append(" ON DUPLICATE KEY UPDATE ").Append(string.Join(", ", conflict.UpdateColumns.Select(column => $"{WrapColumnName(column)} = VALUES({WrapColumnName(column)})")));
    }

    /// <inheritdoc />
    /// <remarks>MariaDB does not support CUBE</remarks>
    public override void AppendCube(QueryBuildContext ctx, IReadOnlyList<GroupByColumn> items) => throw new NotSupportedException("MariaDB does not support CUBE: use WITH ROLLUP, or a UNION ALL of GROUP BY queries");

    /// <inheritdoc />
    /// <remarks>False: MariaDB leaves no warning for a row skipped by UPDATE IGNORE, and MySqlConnector counts it among the rows found, so the rows written cannot be told apart</remarks>
    public override bool CanCountIgnoredUpdates => false;

    /// <inheritdoc />
    /// <remarks>MariaDB does not support GROUPING SETS</remarks>
    public override void AppendGroupingSets(QueryBuildContext ctx, IReadOnlyList<IReadOnlyList<GroupByColumn>> sets) => throw new NotSupportedException("MariaDB does not support GROUPING SETS: use WITH ROLLUP, or a UNION ALL of GROUP BY queries");

    /// <inheritdoc />
    /// <remarks>MariaDB has no GROUPING() function: with WITH ROLLUP the super-aggregate rows are recognized by the NULL of the rolled-up columns</remarks>
    public override bool AppendFunction(QueryBuildContext ctx, FunctionExpression function) => function.Name.ToUpperInvariant() == SqlFunctionNames.GROUPING ? throw new NotSupportedException("MariaDB does not support GROUPING(): recognize the super-aggregate rows of WITH ROLLUP by the NULL of the rolled-up columns") : base.AppendFunction(ctx, function);

    /// <inheritdoc />
    /// <remarks>MariaDB has no FOR SHARE: a shared lock is always <c>LOCK IN SHARE MODE</c>, followed by NOWAIT or SKIP LOCKED (MariaDB 10.6)</remarks>
    public override void AppendLock(QueryBuildContext ctx, LockMode mode, LockWait wait)
    {
        if (mode == LockMode.Update)
        {
            base.AppendLock(ctx, mode, wait);
            return;
        }
        ctx.Sql.Append(" LOCK IN SHARE MODE");
        AppendLockWait(ctx, wait);
    }

    /// <inheritdoc />
    /// <remarks>MariaDB has RETURNING on INSERT since 10.5; <see cref="MySqlDialect.GetLastInsertId"/> still works, for the queries written by hand</remarks>
    public override bool CanReturn => true;

    /// <inheritdoc />
    /// <remarks>The same syntax as <see cref="SqlDialectBase"/>, written again since <see cref="MySqlDialect"/> refuses it</remarks>
    public override void AppendReturning(QueryBuildContext ctx, IReadOnlyList<string> columnNames) => ctx.Sql.Append(" RETURNING ").Append(string.Join(", ", columnNames.Select(WrapColumnName)));

    /// <inheritdoc />
    /// <remarks>MariaDB waits for at most 100,000,000 seconds, less than MySQL, and in strict modes refuses a larger value</remarks>
    public override string GetLockWaitTimeoutSql(uint milliseconds) => milliseconds == TransactionOptions.INFINITE_LOCK_WAIT ? "SET SESSION innodb_lock_wait_timeout = 100000000" : base.GetLockWaitTimeoutSql(milliseconds);
}
