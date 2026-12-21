using System.Globalization;
using Zenze.Ado;
using Zenze.Queries;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;

namespace Zenze.Providers.PostgreSql;

/// <summary>
/// PostgreSQL dialect: identifiers in double quotes, standard string literals (standard_conforming_strings on, the default), <c>LIMIT</c> and <c>OFFSET</c> for paging.
/// The rest is the standard SQL of the base dialect, which PostgreSQL follows: RETURNING, <c>ON CONFLICT ... DO UPDATE SET c = EXCLUDED.c</c>,
/// <c>FOR UPDATE</c> / <c>FOR SHARE</c> with NOWAIT and SKIP LOCKED, ROLLUP, CUBE and GROUPING SETS. PostgreSQL has no index and optimizer hints.
/// Enumerations, json, jsonb and xml: PostgreSQL does not convert a text parameter to them, so the values are cast (<c>CAST(@p0 AS status)</c>),
/// as the generated crudders do; conditions written by hand on these columns need the cast too (<c>SqlExpression.Cast(SqlExpression.Value("paid"), "status")</c>).
/// citext and character(n): PostgreSQL compares them with a text parameter as text, so citext does not ignore the case and neither uses its index; the generated maps cast their values too,
/// while conditions on a column by name need the cast by hand (<c>SqlExpression.Cast(SqlExpression.Value("a@x.it"), "citext")</c>, and <c>"bpchar"</c> for character, since <c>"char"</c> would keep one character).
/// Npgsql reads enumerations as text when the type existed at the first connection of the data source (otherwise reload the types of the connection).
/// <c>FOR UPDATE</c> and <c>FOR SHARE</c> lock every table of the query: PostgreSQL refuses them on the nullable side of an outer join and with DISTINCT, GROUP BY or UNION.
/// </summary>
public sealed class PostgreSqlDialect : SqlDialectBase
{
    /// <summary>
    /// Gets a shared instance of the dialect
    /// </summary>
    public static PostgreSqlDialect Instance { get; } = new();

    /// <inheritdoc />
    public override DatabaseProvider Provider => DatabaseProvider.PostgreSql;

    /// <inheritdoc />
    public override void AppendDbValue(QueryBuildContext ctx, ISqlExpression expression, string dbTypeName, string? dbTypeOwnerSchema)
    {
        ctx.Sql.Append("CAST(");
        expression.AppendQueryStub(ctx);
        ctx.Sql.Append(" AS ");
        if (!string.IsNullOrEmpty(dbTypeOwnerSchema))
        {
            ctx.Sql.Append(QuoteIdentifier(dbTypeOwnerSchema)).Append('.');
        }
        ctx.Sql.Append(dbTypeName).Append(')');
    }

    /// <inheritdoc />
    protected override string QuoteIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";

    /// <inheritdoc />
    /// <remarks>PostgreSQL syntax: <c>LIMIT n OFFSET m</c>, each optional</remarks>
    public override void AppendPaging(QueryBuildContext ctx, long? limit, long? offset, bool hasOrderBy)
    {
        if (limit != null) ctx.Sql.Append(" LIMIT ").Append(limit.Value.ToString(CultureInfo.InvariantCulture));
        if (offset != null) ctx.Sql.Append(" OFFSET ").Append(offset.Value.ToString(CultureInfo.InvariantCulture));
    }

    /// <inheritdoc />
    /// <remarks>False: PostgreSQL has no UPDATE that skips the rows it refuses</remarks>
    public override bool CanCountIgnoredUpdates => false;

    /// <inheritdoc />
    /// <remarks>PostgreSQL sets <c>lock_timeout</c> in milliseconds for the transaction only (<c>SET LOCAL</c>), where 0 means no limit, so there is nothing to put back</remarks>
    public override string GetLockWaitTimeoutSql(uint milliseconds) => $"SET LOCAL lock_timeout = {(milliseconds == TransactionOptions.InfiniteLockWait ? 0 : milliseconds)}";

    /// <inheritdoc />
    /// <remarks>PostgreSQL accepts up to 65,535 parameters in a statement</remarks>
    public override int MaxParameterCount => 65535;
}
