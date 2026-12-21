using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using Zenze.Ado;
using Zenze.Queries;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;

namespace Zenze.Providers.SqlServer;

/// <summary>
/// SQL Server dialect (2019 and later): identifiers in square brackets, <c>TOP (n)</c> and <c>OFFSET ... FETCH</c> for paging, <c>OUTPUT</c> for the returned columns, <c>MERGE ... WITH (HOLDLOCK)</c> for the upsert,
/// the row locks as hints on every table of the query, ROLLUP, CUBE and GROUPING SETS.
/// The parameters get the type SQL Server needs instead of the one the driver would deduce: a text of fixed size, so that its length does not give a plan each, <c>datetime2</c> for a date and time,
/// and for the columns the scaffold marks as <c>varchar</c> or <c>datetime</c> their own type, so that the comparison uses their index. A NULL is written as <c>NULL</c>, without a parameter.
/// SQL Server has no INTERSECT ALL and EXCEPT ALL, no ORDER BY in UPDATE and DELETE and no INSERT that skips the refused rows: the queries that use them throw <see cref="NotSupportedException"/>.
/// </summary>
public sealed class SqlServerDialect : SqlDialectBase
{
    /// <summary>
    /// The longest text of an nvarchar parameter that is not nvarchar(max)
    /// </summary>
    private const int MAX_UNICODE_SIZE = 4000;

    /// <summary>
    /// The longest value of a varchar or varbinary parameter that is not of the max type
    /// </summary>
    private const int MAX_BYTE_SIZE = 8000;

    /// <summary>
    /// The size that gives a parameter the max type
    /// </summary>
    private const int MAX_TYPE_SIZE = -1;

    /// <summary>
    /// The temporary table that holds the keys of the rows inserted in a table with triggers
    /// </summary>
    private const string INSERTED_KEYS_TABLE = "#zenze_inserted";

    /// <summary>
    /// Gets a shared instance of the dialect
    /// </summary>
    public static SqlServerDialect Instance { get; } = new();

    /// <inheritdoc />
    public override DatabaseProvider Provider => DatabaseProvider.SqlServer;

    /// <inheritdoc />
    public override bool HasBracketIdentifiers => true;

    /// <inheritdoc />
    protected override string QuoteIdentifier(string identifier) => $"[{identifier.Replace("]", "]]")}]";

    /// <inheritdoc />
    /// <remarks>Written as a Unicode literal, <c>N'...'</c>, so that no character is lost</remarks>
    protected override string QuoteString(string value) => $"N{base.QuoteString(value)}";

    /// <inheritdoc />
    /// <remarks>SQL Server has no boolean literals (<c>1</c> and <c>0</c>), and reads a date written as text by the language of the session, so dates and times are converted explicitly</remarks>
    public override string WrapValue(object? value) => value switch
    {
        bool boolean => boolean ? "1" : "0",
        DateTime => $"CAST({base.WrapValue(value)} AS datetime2)",
        DateTimeOffset => $"CAST({base.WrapValue(value)} AS datetimeoffset)",
        DateOnly => $"CAST({base.WrapValue(value)} AS date)",
        TimeOnly => $"CAST({base.WrapValue(value)} AS time)",
        _ => base.WrapValue(value)
    };

    /// <inheritdoc />
    /// <remarks>SQL Server takes an untyped NULL parameter as nvarchar, which it does not convert to varbinary</remarks>
    public override bool WritesNullAsLiteral => true;

    /// <inheritdoc />
    /// <remarks>Every simple value gets a type, which <c>Prepare</c> needs too; the unsigned integers, which SQL Server does not have, become the next larger signed type</remarks>
    public override object? ConvertParameterValue(object? value) => value switch
    {
        string text => new DbParameterValue(text, DbType.String) { Size = text.Length <= MAX_UNICODE_SIZE ? MAX_UNICODE_SIZE : MAX_TYPE_SIZE },
        char character => ConvertParameterValue(character.ToString()),
        bool => new DbParameterValue(value, DbType.Boolean),
        byte => new DbParameterValue(value, DbType.Byte),
        sbyte number => new DbParameterValue((short)number, DbType.Int16),
        short => new DbParameterValue(value, DbType.Int16),
        ushort number => new DbParameterValue((int)number, DbType.Int32),
        int => new DbParameterValue(value, DbType.Int32),
        uint number => new DbParameterValue((long)number, DbType.Int64),
        long => new DbParameterValue(value, DbType.Int64),
        ulong number => ConvertParameterValue((decimal)number),
        float => new DbParameterValue(value, DbType.Single),
        double => new DbParameterValue(value, DbType.Double),

        //uso 18 cifre quando bastano e altrimenti 29, il massimo di un decimal di .NET: i valori condividono pochi piani e i calcoli tengono i decimali
        decimal number => new DbParameterValue(number, DbType.Decimal) { Precision = number.Scale <= 18 && decimal.Truncate(Math.Abs(number)).ToString(CultureInfo.InvariantCulture).Length + number.Scale <= 18 ? (byte)18 : (byte)29, Scale = number.Scale },
        DateTime => new DbParameterValue(value, DbType.DateTime2) { Size = 8 },
        DateTimeOffset => new DbParameterValue(value, DbType.DateTimeOffset) { Size = 10 },
        DateOnly => new DbParameterValue(value, DbType.Date),
        TimeOnly or TimeSpan => new DbParameterValue(value, DbType.Time) { Size = 5 },
        Guid => new DbParameterValue(value, DbType.Guid),
        byte[] bytes => new DbParameterValue(bytes, DbType.Binary) { Size = bytes.Length <= MAX_BYTE_SIZE ? MAX_BYTE_SIZE : MAX_TYPE_SIZE },
        Enum => ConvertParameterValue(Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType()), CultureInfo.InvariantCulture)),
        _ => value
    };

    /// <inheritdoc />
    /// <remarks>The scaffold marks the columns whose type a parameter deduced from the .NET value would not match: <c>varchar</c> (also char and text) and <c>datetime</c> (also smalldatetime).
    /// The value is a parameter of that type, without a cast in the query; an expression is written as it is</remarks>
    public override void AppendDbValue(QueryBuildContext ctx, ISqlExpression expression, string dbTypeName, string? dbTypeOwnerSchema)
    {
        object? value = (expression as ValueExpression)?.Value;
        switch (dbTypeName)
        {
            case "varchar" when value is string text:
                ctx.Sql.Append(ctx.AddParameter(new DbParameterValue(text, DbType.AnsiString) { Size = text.Length <= MAX_BYTE_SIZE ? MAX_BYTE_SIZE : MAX_TYPE_SIZE }));
                break;
            case "datetime" when value is DateTime:
                ctx.Sql.Append(ctx.AddParameter(new DbParameterValue(value, DbType.DateTime)));
                break;
            default:
                expression.AppendQueryStub(ctx);
                break;
        }
    }

    /// <inheritdoc />
    /// <remarks>SQL Server syntax: <c>TOP (n)</c></remarks>
    public override bool AppendTop(QueryBuildContext ctx, long limit)
    {
        ctx.Sql.Append("TOP (").Append(limit.ToString(CultureInfo.InvariantCulture)).Append(") ");
        return true;
    }

    /// <inheritdoc />
    /// <remarks>SQL Server syntax: <c>OFFSET m ROWS FETCH NEXT n ROWS ONLY</c>, which needs an ORDER BY and at least one row to read</remarks>
    public override void AppendPaging(QueryBuildContext ctx, long? limit, long? offset, bool hasOrderBy)
    {
        if (!hasOrderBy)
        {
            throw new NotSupportedException("SQL Server needs an ORDER BY to skip rows or to limit a combined query: add OrderBy, which also makes the pages stable");
        }
        if (limit == 0)
        {
            throw new NotSupportedException("SQL Server cannot limit a combined query to zero rows: do not run the query");
        }
        ctx.Sql.Append(" OFFSET ").Append((offset ?? 0).ToString(CultureInfo.InvariantCulture)).Append(" ROWS");
        if (limit != null)
        {
            ctx.Sql.Append(" FETCH NEXT ").Append(limit.Value.ToString(CultureInfo.InvariantCulture)).Append(" ROWS ONLY");
        }
    }

    /// <inheritdoc />
    /// <remarks>Nothing: SQL Server writes the lock as a hint on each table, in <see cref="AppendTableHints"/></remarks>
    public override void AppendLock(QueryBuildContext ctx, LockMode mode, LockWait wait)
    {
    }

    /// <inheritdoc />
    /// <remarks>SQL Server syntax: <c>WITH (UPDLOCK, ROWLOCK)</c> for FOR UPDATE and <c>WITH (REPEATABLEREAD, ROWLOCK)</c> for FOR SHARE, with <c>NOWAIT</c> or <c>READPAST</c>, in one list with the hint of the table.
    /// An update lock keeps out the other update locks and the writes but not the shared locks, which make its transaction wait only when it writes the row</remarks>
    public override void AppendTableHints(QueryBuildContext ctx, ITableHint? hint, RowLock? rowLock)
    {
        if (rowLock is not { } value)
        {
            hint?.Append(ctx);
            return;
        }

        //unisco l'hint della tabella e il lock, perché SQL Server accetta un solo WITH per tabella
        List<string> hints = hint switch
        {
            null => [],
            TableHint tableHint => [.. tableHint.Hints],
            _ => throw new NotSupportedException($"{hint.GetType().Name} is not a table hint of SQL Server: use TableHint")
        };
        hints.Add(value.Mode == LockMode.Update ? "UPDLOCK" : "REPEATABLEREAD");
        hints.Add("ROWLOCK");
        if (value.Wait == LockWait.NoWait)
        {
            hints.Add("NOWAIT");
        }
        else if (value.Wait == LockWait.SkipLocked)
        {
            hints.Add("READPAST");
        }
        TableHint.Append(ctx, hints);
    }

    /// <inheritdoc />
    /// <remarks>Without conflicts SQL Server writes <c>INSERT INTO t (a) OUTPUT inserted.id VALUES (...)</c>; an upsert is a <c>MERGE</c> with HOLDLOCK, so that two sessions do not both insert the same key,
    /// which needs the key columns among the inserted ones and refuses the same key twice in its rows.
    /// On a mapped table with triggers OUTPUT cannot return the rows, so the keys go to a temporary table and the rows are read after the triggers ran</remarks>
    public override bool AppendInsert(QueryBuildContext ctx, InsertStatement statement)
    {
        if (statement.Hints.Count > 0)
        {
            AppendOptimizerHints(ctx, statement.Hints);
        }
        if (statement.Modifiers.Contains(IgnoreModifier.Instance))
        {
            throw new NotSupportedException("SQL Server has no INSERT that skips every row it refuses: use OnConflictIgnore with the columns of the unique key");
        }
        if (statement.Modifiers.FirstOrDefault(modifier => modifier is not IdentityInsertModifier) is { } unknown)
        {
            throw new NotSupportedException($"SQL Server does not support the {unknown.GetType().Name} modifier on an INSERT");
        }

        string table = WrapTableName(statement.TableName);
        bool isIdentityInsert = statement.Modifiers.Count > 0;
        if (isIdentityInsert)
        {
            ctx.Sql.Append("SET IDENTITY_INSERT ").Append(table).Append(" ON; ");
        }

        //su una tabella con trigger raccolgo le chiavi in una tabella temporanea con i tipi delle colonne; la UNION toglie alla copia la proprietà IDENTITY, che rifiuterebbe i valori
        TableMapBase? triggerTable = statement is { ReturningColumns.Count: > 0, Table: { } map } && map.GetHasTriggers() && map.GetPrimaryKey().Count > 0 ? statement.Table : null;
        string keys = triggerTable == null ? "" : string.Join(", ", triggerTable.GetPrimaryKey().Select(column => WrapColumnName(column.Name)));
        if (triggerTable != null)
        {
            ctx.Sql.Append($"DROP TABLE IF EXISTS {INSERTED_KEYS_TABLE}; SELECT {keys} INTO {INSERTED_KEYS_TABLE} FROM {table} WHERE 1 = 0 UNION ALL SELECT {keys} FROM {table} WHERE 1 = 0; ");
        }

        string output = statement.ReturningColumns.Count == 0 ? "" : triggerTable == null
            ? $" OUTPUT {string.Join(", ", statement.ReturningColumns.Select(column => $"inserted.{WrapColumnName(column)}"))}"
            : $" OUTPUT {string.Join(", ", triggerTable.GetPrimaryKey().Select(column => $"inserted.{WrapColumnName(column.Name)}"))} INTO {INSERTED_KEYS_TABLE} ({keys})";
        string columns = string.Join(", ", statement.Columns.Select(WrapColumnName));
        if (statement.Conflict == null)
        {
            ctx.Sql.Append($"INSERT INTO {table} ({columns}){output} ");
            AppendRows(ctx, statement);
        }
        else
        {
            //scrivo l'upsert come MERGE, che confronta la chiave con i valori inseriti: deve essere indicata e avere un valore
            InsertConflict conflict = statement.Conflict;
            if (conflict.KeyColumns.Count == 0)
            {
                throw new NotSupportedException("SQL Server needs the columns of the unique key that detects the conflict: pass them to OnConflictUpdate or OnConflictIgnore");
            }
            if (conflict.KeyColumns.FirstOrDefault(key => !statement.Columns.Contains(key, StringComparer.OrdinalIgnoreCase)) is { } missing)
            {
                throw new NotSupportedException($"SQL Server compares the key of the conflict with the inserted values, and the column {missing} is not inserted: add its value");
            }
            ctx.Sql.Append($"MERGE INTO {table} WITH (HOLDLOCK) AS [target] USING (");
            AppendRows(ctx, statement);
            ctx.Sql.Append($") AS [source] ({columns}) ON ").Append(string.Join(" AND ", conflict.KeyColumns.Select(key => $"[target].{WrapColumnName(key)} = [source].{WrapColumnName(key)}")));
            if (conflict.UpdateColumns.Count > 0)
            {
                ctx.Sql.Append(" WHEN MATCHED THEN UPDATE SET ").Append(string.Join(", ", conflict.UpdateColumns.Select(column => $"{WrapColumnName(column)} = [source].{WrapColumnName(column)}")));
            }
            ctx.Sql.Append($" WHEN NOT MATCHED THEN INSERT ({columns}) VALUES ({string.Join(", ", statement.Columns.Select(column => $"[source].{WrapColumnName(column)}"))}){output};");
        }

        if (triggerTable != null)
        {
            ctx.Sql.Append($"; SELECT {string.Join(", ", statement.ReturningColumns.Select(column => $"[t].{WrapColumnName(column)}"))} FROM {table} AS [t] INNER JOIN {INSERTED_KEYS_TABLE} AS [k] ON ")
                .Append(string.Join(" AND ", triggerTable.GetPrimaryKey().Select(column => $"[k].{WrapColumnName(column.Name)} = [t].{WrapColumnName(column.Name)}"))).Append($"; DROP TABLE {INSERTED_KEYS_TABLE}");
        }

        //un comando con parametri riporta da sé l'impostazione com'era; senza parametri lo faccio io, dopo aver letto il conteggio delle righe che il SET azzererebbe
        if (isIdentityInsert && ctx.Parameters.Count == 0)
        {
            if (statement.ReturningColumns.Count == 0 && statement.Table is { } changed && changed.GetHasTriggers())
            {
                ctx.Sql.Append(OwnRowCountSql);
            }
            ctx.Sql.Append("; SET IDENTITY_INSERT ").Append(table).Append(" OFF");
        }
        return true;
    }

    /// <inheritdoc />
    /// <remarks>SqlClient adds the rows written by the triggers without SET NOCOUNT ON to the ones of the statement, even when the statement writes none</remarks>
    public override string? OwnRowCountSql => "; SELECT @@ROWCOUNT";

    /// <inheritdoc />
    /// <remarks>False: SQL Server has no UPDATE that skips the rows it refuses</remarks>
    public override bool CanCountIgnoredUpdates => false;

    /// <inheritdoc />
    /// <remarks>SQL Server syntax: <c>UPDATE a SET ... FROM a INNER JOIN b ON ...</c> and <c>DELETE a FROM a INNER JOIN b ON ...</c></remarks>
    public override bool CanJoinInUpdateAndDelete => true;

    /// <inheritdoc />
    /// <remarks>False: SQL Server syntax is <c>UPDATE o SET ... FROM orders AS o</c></remarks>
    public override bool CanAliasUpdateAndDelete => false;

    /// <inheritdoc />
    /// <remarks>SQL Server sets <c>LOCK_TIMEOUT</c> in milliseconds for the session, where -1 means no limit</remarks>
    public override string GetLockWaitTimeoutSql(uint milliseconds) => $"SET LOCK_TIMEOUT {(milliseconds == TransactionOptions.InfiniteLockWait ? -1 : milliseconds)}";

    /// <inheritdoc />
    public override string? GetLockWaitTimeoutRestoreSql() => "SET LOCK_TIMEOUT -1";

    /// <inheritdoc />
    /// <remarks>SQL Server accepts up to 2,100 parameters in a request, two of which carry the text of the command and the list of its parameters</remarks>
    public override int MaxParameterCount => 2098;

    /// <inheritdoc />
    /// <remarks>SQL Server accepts up to 1,000 rows in the VALUES of an INSERT</remarks>
    public override int MaxInsertRowCount => 1000;

    /// <inheritdoc />
    /// <remarks>SQL Server writes WITH also for recursive common table expressions, which stop at 100 levels by default</remarks>
    public override string GetWithKeyword(bool recursive) => "WITH";

    /// <inheritdoc />
    /// <remarks>SQL Server accepts WITH only at the start of a statement</remarks>
    public override bool CanNestWith => false;

    /// <inheritdoc />
    /// <remarks>SQL Server accepts ORDER BY in a subquery only with TOP or OFFSET</remarks>
    public override bool CanSortSubqueries => false;

    /// <inheritdoc />
    /// <remarks>SQL Server has UNION and UNION ALL, INTERSECT and EXCEPT, without ALL</remarks>
    public override string GetSetOperationKeyword(SetOperation operation, bool all) => all && operation != SetOperation.Union ? throw new NotSupportedException($"SQL Server does not support {operation.ToString().ToUpperInvariant()} ALL") : base.GetSetOperationKeyword(operation, all);

    /// <inheritdoc />
    /// <remarks>SQL Server refuses an ORDER BY inside the parentheses of a combined query: a sorted query is written as <c>SELECT * FROM (query) AS combined</c>, so its columns need names</remarks>
    public override void AppendCombinedQuery(QueryBuildContext ctx, IQuery query)
    {
        if (query is not SelectQuery { IsSorted: true })
        {
            base.AppendCombinedQuery(ctx, query);
            return;
        }
        ctx.Sql.Append("SELECT * FROM (");
        query.AppendQueryStub(ctx);
        ctx.Sql.Append(") AS ").Append(WrapAlias("combined"));
    }

    /// <inheritdoc />
    protected override string GetCastTypeName(SqlDataType type) => type switch
    {
        SqlDataType.Text => "nvarchar(max)",
        SqlDataType.Decimal => "decimal(38, 10)",
        SqlDataType.DateTime => "datetime2",
        _ => base.GetCastTypeName(type)
    };

    /// <inheritdoc />
    /// <remarks>CONCAT is written with <c>+</c> on texts, so that a NULL gives NULL as on the other databases; the length counts the trailing spaces too, which LEN leaves out;
    /// the current date and time are the ones of <c>SYSDATETIME()</c>; MOD is the operator <c>%</c>. SQL Server has no NTH_VALUE. AVG is written as it is: on an integer column SQL Server gives an integer, so convert the column first to keep the decimals</remarks>
    public override bool AppendFunction(QueryBuildContext ctx, FunctionExpression function)
    {
        IReadOnlyList<ISqlExpression> args = function.Arguments;
        switch (function.Name.ToUpperInvariant())
        {
            case SqlFunctionNames.CONCAT when args.Count > 0:
                ctx.Sql.Append('(');
                for (int i = 0; i < args.Count; i++)
                {
                    if (i > 0)
                    {
                        ctx.Sql.Append(" + ");
                    }
                    AppendCast(ctx, args[i], SqlDataType.Text);
                }
                ctx.Sql.Append(')');
                return true;
            case SqlFunctionNames.LENGTH when args.Count == 1:
                ctx.Sql.Append("(LEN(");
                AppendCast(ctx, args[0], SqlDataType.Text);
                ctx.Sql.Append(" + N'.') - 1)");
                return true;
            case SqlFunctionNames.SUBSTRING when args.Count == 2:
                FunctionExpression.AppendCall(ctx, "SUBSTRING", [args[0], args[1], SqlExpression.Int(int.MaxValue)]);
                return true;
            case SqlFunctionNames.SUBSTRING or SqlFunctionNames.YEAR or SqlFunctionNames.MONTH or SqlFunctionNames.DAY:
                return false;
            case SqlFunctionNames.HOUR or SqlFunctionNames.MINUTE or SqlFunctionNames.SECOND when args.Count == 1:
                ctx.Sql.Append("DATEPART(").Append(function.Name.ToLowerInvariant()).Append(", ");
                args[0].AppendQueryStub(ctx);
                ctx.Sql.Append(')');
                return true;
            case SqlFunctionNames.ROUND when args.Count == 1:
                FunctionExpression.AppendCall(ctx, "ROUND", [args[0], SqlExpression.Int(0)]);
                return true;
            case SqlFunctionNames.MOD when args.Count == 2:
                ctx.Sql.Append('(');
                args[0].AppendQueryStub(ctx);
                ctx.Sql.Append(" % ");
                args[1].AppendQueryStub(ctx);
                ctx.Sql.Append(')');
                return true;
            case SqlFunctionNames.CURRENT_TIMESTAMP when args.Count == 0:
                ctx.Sql.Append("SYSDATETIME()");
                return true;
            case SqlFunctionNames.CURRENT_DATE when args.Count == 0:
                ctx.Sql.Append("CAST(SYSDATETIME() AS date)");
                return true;
            case SqlFunctionNames.NTH_VALUE:
                throw new NotSupportedException("SQL Server has no NTH_VALUE: number the rows with RowNumberOver in a subquery and filter the one you need");
            default:
                return base.AppendFunction(ctx, function);
        }
    }

    /// <summary>
    /// Writes the rows of an INSERT or of the source of a MERGE: the query, or the list of values
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="statement">The parts of the INSERT</param>
    private static void AppendRows(QueryBuildContext ctx, InsertStatement statement)
    {
        if (statement.Source != null)
        {
            statement.Source.AppendQueryStub(ctx);
            return;
        }
        ctx.Sql.Append("VALUES ");
        for (int i = 0; i < statement.Rows.Count; i++)
        {
            ctx.Sql.Append(i > 0 ? ", (" : "(");
            AppendList(ctx, statement.Rows[i]);
            ctx.Sql.Append(')');
        }
    }
}
