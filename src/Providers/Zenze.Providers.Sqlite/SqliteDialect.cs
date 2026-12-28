using System;
using System.Collections.Generic;
using System.Globalization;
using Zenze.Ado;
using Zenze.Queries.Clauses;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Statements;

namespace Zenze.Providers.Sqlite;

/// <summary>
/// Implements the SQLite dialect: identifiers in double quotes, <c>LIMIT</c> and <c>OFFSET</c> for paging, RETURNING, <c>ON CONFLICT ... DO UPDATE SET c = excluded.c</c>,
/// RIGHT and FULL joins (SQLite 3.39 and later, as bundled by Microsoft.Data.Sqlite), window functions and common table expressions.
/// SQLite has no row locks (a write transaction locks the whole database), no ROLLUP, CUBE and GROUPING SETS, no INTERSECT ALL and EXCEPT ALL,
/// no index and optimizer hints: the queries that use them throw <see cref="NotSupportedException"/>.
/// The schema of a table is the name of an attached database (<c>main</c>, <c>temp</c> or the name given to ATTACH DATABASE).
/// SQLite stores the value of a column with the type of the value, not of the column, so equal values compare equal only when they are written the same way:
/// the parameters are written as Microsoft.Data.Sqlite writes them (dates and times as text, GUIDs as uppercase text), except the decimals,
/// which the driver writes as text and are passed as <see cref="double"/>, so that they compare as numbers also with expressions and aggregates
/// (only in the queries built by Zenze: the parameters of raw SQL reach the driver as they are);
/// the literals of <see cref="WrapValue"/> use the same forms.
/// </summary>
public sealed class SqliteDialect : SqlDialectBase
{
    /// <summary>
    /// Gets a shared instance of the dialect
    /// </summary>
    public static SqliteDialect Instance { get; } = new();

    /// <inheritdoc />
    public override DatabaseProvider Provider => DatabaseProvider.Sqlite;

    /// <inheritdoc />
    protected override string QuoteIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";

    /// <inheritdoc />
    /// <remarks>SQLite syntax: <c>LIMIT n OFFSET m</c>; an offset without limit is written with <c>LIMIT -1</c>, since SQLite accepts OFFSET only after LIMIT</remarks>
    public override void AppendPaging(QueryBuildContext ctx, long? limit, long? offset, bool hasOrderBy)
    {
        ctx.Sql.Append(" LIMIT ").Append(limit != null ? limit.Value.ToString(CultureInfo.InvariantCulture) : "-1");
        if (offset != null) ctx.Sql.Append(" OFFSET ").Append(offset.Value.ToString(CultureInfo.InvariantCulture));
    }

    /// <inheritdoc />
    /// <remarks>SQLite has no row locks: a transaction that writes locks the whole database until it ends</remarks>
    public override void AppendLock(QueryBuildContext ctx, LockMode mode, LockWait wait) => throw new NotSupportedException("SQLite has no row locks: a write transaction locks the whole database");

    /// <inheritdoc />
    public override void AppendRollup(QueryBuildContext ctx, IReadOnlyList<GroupByColumn> items) => throw new NotSupportedException("SQLite does not support ROLLUP");

    /// <inheritdoc />
    public override void AppendCube(QueryBuildContext ctx, IReadOnlyList<GroupByColumn> items) => throw new NotSupportedException("SQLite does not support CUBE");

    /// <inheritdoc />
    public override void AppendGroupingSets(QueryBuildContext ctx, IReadOnlyList<IReadOnlyList<GroupByColumn>> sets) => throw new NotSupportedException("SQLite does not support GROUPING SETS");

    /// <inheritdoc />
    /// <remarks>
    /// With a conflict clause the query is written as a subquery with <c>WHERE TRUE</c>: SQLite would otherwise read the ON of <c>ON CONFLICT</c>
    /// as the condition of a join, when the query ends with its FROM clause
    /// </remarks>
    public override void AppendInsertSelect(QueryBuildContext ctx, IQuery source, bool hasConflict)
    {
        if (!hasConflict)
        {
            source.AppendQueryStub(ctx);
            return;
        }
        ctx.Sql.Append("SELECT * FROM (");
        source.AppendQueryStub(ctx);
        ctx.Sql.Append(") WHERE TRUE");
    }

    /// <inheritdoc />
    /// <remarks>SQLite writes <c>OR IGNORE</c> after INSERT and UPDATE: the rows that violate a UNIQUE, PRIMARY KEY, NOT NULL or CHECK constraint
    /// are skipped, a foreign key violation is still an error. It has no such DELETE</remarks>
    public override bool AppendModifier(QueryBuildContext ctx, QueryKind kind, IQueryModifier modifier)
    {
        if (modifier is IgnoreModifier && kind is QueryKind.Insert or QueryKind.Update)
        {
            ctx.Sql.Append("OR IGNORE ");
            return true;
        }
        return base.AppendModifier(ctx, kind, modifier);
    }

    /// <inheritdoc />
    /// <remarks>SQLite accepts up to 32,766 parameters in a statement (SQLite 3.32 and later)</remarks>
    public override int MaxParameterCount => 32766;

    /// <inheritdoc />
    /// <remarks>SQLite has UNION and UNION ALL, INTERSECT and EXCEPT, without ALL</remarks>
    public override string GetSetOperationKeyword(SetOperation operation, bool all) => all && operation != SetOperation.Union ? throw new NotSupportedException($"SQLite does not support {operation.ToString().ToUpperInvariant()} ALL") : base.GetSetOperationKeyword(operation, all);

    /// <inheritdoc />
    /// <remarks>SQLite refuses a parenthesized query after UNION, INTERSECT and EXCEPT: the query is written as <c>SELECT * FROM (query)</c>, which keeps its own ORDER BY and LIMIT</remarks>
    public override void AppendCombinedQuery(QueryBuildContext ctx, IQuery query)
    {
        ctx.Sql.Append("SELECT * FROM (");
        query.AppendQueryStub(ctx);
        ctx.Sql.Append(')');
    }

    /// <inheritdoc />
    /// <remarks>A decimal is passed as <see cref="double"/>: the driver would write it as text, which SQLite sorts after every number when it is compared with an expression</remarks>
    public override object? ToParameterValue(object? value) => value is decimal d ? (double)d : value;

    /// <inheritdoc />
    /// <remarks>GUIDs and times are written as Microsoft.Data.Sqlite writes their parameters: GUIDs in uppercase, times with seven decimal digits when they have a fraction of second</remarks>
    public override string WrapValue(object? value) => value switch
    {
        Guid g => QuoteString(g.ToString().ToUpperInvariant()),
        TimeOnly t => QuoteString(t.ToString(t.Ticks % TimeSpan.TicksPerSecond == 0 ? "HH:mm:ss" : "HH:mm:ss.fffffff", CultureInfo.InvariantCulture)),
        _ => base.WrapValue(value)
    };

    /// <inheritdoc />
    protected override string GetCastTypeName(SqlDataType type) => type switch
    {
        SqlDataType.Text => "TEXT",
        SqlDataType.Integer => "INTEGER",
        SqlDataType.Decimal => "NUMERIC",
        _ => base.GetCastTypeName(type)
    };

    /// <inheritdoc />
    /// <remarks>SQLite has no date types: dates and timestamps are written with <c>date(x)</c> and <c>datetime(x)</c>, which give the text format of the database</remarks>
    public override void AppendCast(QueryBuildContext ctx, ISqlExpression expression, SqlDataType type)
    {
        if (type is SqlDataType.Date or SqlDataType.DateTime)
        {
            ctx.Sql.Append(type == SqlDataType.Date ? "date(" : "datetime(");
            expression.AppendQueryStub(ctx);
            ctx.Sql.Append(')');
            return;
        }
        base.AppendCast(ctx, expression, type);
    }

    /// <inheritdoc />
    /// <remarks>SQLite writes the parts of a date as <c>CAST(strftime('%Y', x) AS INTEGER)</c>; it writes the length as <c>LENGTH</c> and the substring as <c>SUBSTR(text, start, length)</c>; CONCAT is written with <c>||</c>; GROUPING() is refused, since SQLite has no ROLLUP</remarks>
    public override bool AppendFunction(QueryBuildContext ctx, FunctionExpression function)
    {
        IReadOnlyList<ISqlExpression> args = function.Arguments;
        switch (function.Name.ToUpperInvariant())
        {
            case SqlFunctionNames.LENGTH:
                FunctionExpression.AppendCall(ctx, "LENGTH", args);
                return true;
            case SqlFunctionNames.SUBSTRING:
                FunctionExpression.AppendCall(ctx, "SUBSTR", args);
                return true;
            case SqlFunctionNames.YEAR or SqlFunctionNames.MONTH or SqlFunctionNames.DAY or SqlFunctionNames.HOUR or SqlFunctionNames.MINUTE or SqlFunctionNames.SECOND when args.Count == 1:
                //leggo la parte con strftime, che restituisce testo, e la converto in intero
                string format = function.Name.ToUpperInvariant() switch
                {
                    SqlFunctionNames.YEAR => "%Y",
                    SqlFunctionNames.MONTH => "%m",
                    SqlFunctionNames.DAY => "%d",
                    SqlFunctionNames.HOUR => "%H",
                    SqlFunctionNames.MINUTE => "%M",
                    _ => "%S"
                };
                ctx.Sql.Append("CAST(strftime('").Append(format).Append("', ");
                args[0].AppendQueryStub(ctx);
                ctx.Sql.Append(") AS INTEGER)");
                return true;
            case SqlFunctionNames.GROUPING:
                throw new NotSupportedException("SQLite does not support GROUPING()");
            default:
                return base.AppendFunction(ctx, function);
        }
    }
}
