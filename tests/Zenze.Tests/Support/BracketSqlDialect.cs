using System;
using System.Data;
using System.Linq;
using Zenze.Ado;
using Zenze.Queries;
using Zenze.Queries.Dialects;

namespace Zenze.Tests.Support;

/// <summary>
/// Dialect that uses every hook of the base dialect for the databases whose syntax differs from the standard one in the place of the clauses:
/// identifiers in square brackets, TOP, locks as table hints, UPDATE with a FROM clause, the returned columns before the rows, NULL without a parameter, typed parameters and few rows for each INSERT
/// </summary>
public sealed class BracketSqlDialect : SqlDialectBase
{
    /// <summary>
    /// Gets a shared instance of the dialect
    /// </summary>
    public static BracketSqlDialect Instance { get; } = new();

    /// <inheritdoc />
    public override bool WritesNullAsLiteral => true;

    /// <inheritdoc />
    public override bool CanJoinInUpdateAndDelete => true;

    /// <inheritdoc />
    public override bool CanAliasUpdateAndDelete => false;

    /// <inheritdoc />
    public override bool HasBracketIdentifiers => true;

    /// <inheritdoc />
    public override int MaxInsertRowCount => 2;

    /// <inheritdoc />
    protected override string QuoteIdentifier(string identifier) => $"[{identifier.Replace("]", "]]")}]";

    /// <inheritdoc />
    public override object? ConvertParameterValue(object? value) => value is string text ? new DbParameterValue(text, DbType.String) { Size = 4000 } : value;

    /// <inheritdoc />
    public override bool AppendTop(QueryBuildContext ctx, long limit)
    {
        ctx.Sql.Append("TOP (").Append(limit).Append(") ");
        return true;
    }

    /// <inheritdoc />
    public override void AppendLock(QueryBuildContext ctx, LockMode mode, LockWait wait)
    {
    }

    /// <inheritdoc />
    public override void AppendTableHints(QueryBuildContext ctx, ITableHint? hint, RowLock? rowLock)
    {
        base.AppendTableHints(ctx, hint, rowLock);
        if (rowLock is { } value)
        {
            ctx.Sql.Append(" WITH (").Append(value.Mode == LockMode.Update ? "UPDLOCK" : "REPEATABLEREAD").Append(value.Wait == LockWait.SkipLocked ? ", READPAST)" : ")");
        }
    }

    /// <inheritdoc />
    public override bool AppendInsert(QueryBuildContext ctx, InsertStatement statement)
    {
        if (statement.Source != null || statement.ReturningColumns.Count == 0)
        {
            return false;
        }
        if (statement.Modifiers.Count > 0 || statement.Hints.Count > 0)
        {
            throw new NotSupportedException("The modifiers and the hints of an INSERT are not supported");
        }
        ctx.Sql.Append("INSERT INTO ").Append(WrapTableName(statement.TableName)).Append(" (").Append(String.Join(", ", statement.Columns.Select(WrapColumnName)))
            .Append(") OUTPUT ").Append(String.Join(", ", statement.ReturningColumns.Select(column => $"inserted.{WrapColumnName(column)}"))).Append(" VALUES ");
        for (int i = 0; i < statement.Rows.Count; i++)
        {
            ctx.Sql.Append(i > 0 ? ", (" : "(");
            AppendList(ctx, statement.Rows[i]);
            ctx.Sql.Append(')');
        }
        return true;
    }
}
