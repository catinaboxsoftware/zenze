using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Providers.SqlServer;
using Zenze.Queries.Clauses;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL written for SQL Server where it differs from the standard one, the types of its parameters and what it refuses
/// </summary>
public sealed class SqlServerDialectTests
{
    /// <summary>
    /// Checks that a SELECT writes TOP or OFFSET and FETCH, the lock and the hint of a table in one list, and refuses to skip rows without an order
    /// </summary>
    [Fact]
    public void WritesPagingAndHints()
    {
        Assert.Equal("SELECT TOP (5) [id] FROM [dbo].[t]", GetSql(new SelectQuery().Select("id").From("dbo.t").Limit(5)));
        Assert.Equal("SELECT [id] FROM [t] ORDER BY [id] ASC OFFSET 10 ROWS FETCH NEXT 5 ROWS ONLY", GetSql(new SelectQuery().Select("id").From("t").OrderBy("id").Limit(5).Offset(10)));
        Assert.Equal("SELECT [id] FROM [t] ORDER BY [id] ASC OFFSET 10 ROWS", GetSql(new SelectQuery().Select("id").From("t").OrderBy("id").Offset(10)));
        Assert.Throws<NotSupportedException>(() => GetSql(new SelectQuery().Select("id").From("t").Offset(10)));
        Assert.Throws<NotSupportedException>(() => GetSql(new SelectQuery().Select("id").From("t").Union(new SelectQuery().Select("id").From("u")).OrderBy("id").Limit(0)));

        Assert.Equal("SELECT [o].[id] FROM [orders] AS [o] WITH (INDEX ([ix a]), UPDLOCK, ROWLOCK, NOWAIT)", GetSql(new SelectQuery().Select("o.id").From("orders", "o").AddTableHint("o", TableHint.Index("ix a")).ForUpdate(LockWait.NoWait)));
        Assert.Equal("SELECT [id] FROM [t] WITH (REPEATABLEREAD, ROWLOCK)", GetSql(new SelectQuery().Select("id").From("t").ForShare()));
        Assert.Equal("SELECT [id] FROM [t] WITH (FORCESEEK)", GetSql(new SelectQuery().Select("id").From("t").AddTableHint("t", TableHint.ForceSeek())));
        Assert.Throws<ArgumentException>(() => TableHint.Index());
        Assert.Throws<NotSupportedException>(() => GetSql(new SelectQuery().Select("id").From("t").AddTableHint("t", new OtherHint()).ForUpdate()));
        Assert.Throws<NotSupportedException>(() => GetSql(new SelectQuery().AddHint(new OptimizerHint("X")).Select("id").From("t")));
    }

    /// <summary>
    /// Checks that a sorted query combined with another one is written as a derived table, the others in parentheses, and INTERSECT ALL is refused; a recursive CTE is written with WITH
    /// </summary>
    [Fact]
    public void WritesCombinedQueries()
    {
        SelectQuery last = new SelectQuery().Select("id").From("u").OrderBy("id").Limit(1);
        Assert.Equal("SELECT [id] FROM [t] UNION ALL SELECT * FROM (SELECT TOP (1) [id] FROM [u] ORDER BY [id] ASC) AS [combined]", GetSql(new SelectQuery().Select("id").From("t").UnionAll(last)));
        Assert.Equal("SELECT [id] FROM [t] EXCEPT (SELECT [id] FROM [u])", GetSql(new SelectQuery().Select("id").From("t").Except(new SelectQuery().Select("id").From("u"))));
        Assert.Throws<NotSupportedException>(() => GetSql(new SelectQuery().Select("id").From("t").IntersectAll(last)));
        Assert.StartsWith("WITH [c] AS (", GetSql(new SelectQuery().WithRecursive("c", last).Select("id").From("c")));

        //l'ordine di una sottoquery senza limite richiede la paginazione, e una sottoquery non può avere un suo WITH
        SelectQuery sorted = new SelectQuery().Select("id").From("u").OrderBy("id");
        Assert.Equal("SELECT * FROM (SELECT [id] FROM [u] ORDER BY [id] ASC OFFSET 0 ROWS) AS [x] ORDER BY [id] ASC", GetSql(new SelectQuery().From(sorted, "x").OrderBy("id")));
        Assert.EndsWith("SELECT * FROM (SELECT [id] FROM [u] ORDER BY [id] ASC OFFSET 0 ROWS) AS [combined]", GetSql(new SelectQuery().Select("id").From("t").UnionAll(sorted)));
        SelectQuery withCte = new SelectQuery().With("c", sorted).Select("id").From("c");
        Assert.Throws<NotSupportedException>(() => GetSql(new InsertQuery().Into("t").Select(withCte, "id")));
        Assert.Throws<NotSupportedException>(() => GetSql(new SelectQuery().From(withCte, "x")));
        Assert.Equal("INSERT INTO \"t\" (\"id\") WITH \"c\" AS (SELECT \"id\" FROM \"u\" ORDER BY \"id\" ASC) SELECT \"id\" FROM \"c\"", new InsertQuery().Into("t").Select(withCte, "id").GetQuery(AnsiSqlDialect.Instance).query);
    }

    /// <summary>
    /// Checks that an INSERT writes OUTPUT before the rows; the upsert is a MERGE that needs the key columns among the inserted ones; Ignore and unknown modifiers are refused
    /// </summary>
    [Fact]
    public void WritesInsertsAndUpserts()
    {
        InsertQuery Create() => new InsertQuery().Into("users").Values(("id", 1), ("email", null));
        Assert.Equal("INSERT INTO [users] ([id], [email]) OUTPUT inserted.[id] VALUES (@p0, NULL)", GetSql(Create().Returning("id")));
        const string MERGE = "MERGE INTO [users] WITH (HOLDLOCK) AS [target] USING (VALUES (@p0, NULL)) AS [source] ([id], [email]) ON [target].[id] = [source].[id]";
        Assert.Equal(MERGE + " WHEN MATCHED THEN UPDATE SET [email] = [source].[email] WHEN NOT MATCHED THEN INSERT ([id], [email]) VALUES ([source].[id], [source].[email]) OUTPUT inserted.[id];", GetSql(Create().OnConflictUpdate(["id"], "email").Returning("id")));
        Assert.Equal(MERGE + " WHEN NOT MATCHED THEN INSERT ([id], [email]) VALUES ([source].[id], [source].[email]);", GetSql(Create().OnConflictIgnore("id")));
        Assert.Equal("MERGE INTO [users] WITH (HOLDLOCK) AS [target]\nUSING (\n    SELECT [id]\n    FROM [staging]\n) AS [source] ([id]) ON [target].[id] = [source].[id]\nWHEN NOT MATCHED THEN INSERT ([id]) VALUES ([source].[id]);",
            new InsertQuery().Into("users").Select(new SelectQuery().Select("id").From("staging"), "id").OnConflictIgnore("id").GetQuery(SqlServerDialect.Instance, QueryFormat.Indented).query);
        Assert.Throws<NotSupportedException>(() => GetSql(Create().OnConflictIgnore()));
        Assert.Throws<NotSupportedException>(() => GetSql(Create().OnConflictIgnore("code")));
        Assert.Throws<NotSupportedException>(() => GetSql(Create().Ignore()));
        Assert.Throws<NotSupportedException>(() => GetSql(Create().AddModifier(new OtherModifier())));
        Assert.Throws<NotSupportedException>(() => GetSql(Create().AddHint(new OptimizerHint("X"))));

        //un comando con parametri riporta da sé IDENTITY_INSERT com'era, uno senza lo fa con un'altra istruzione
        Assert.Equal("SET IDENTITY_INSERT [users] ON; INSERT INTO [users] ([id], [email]) VALUES (@p0, NULL)", GetSql(Create().AddModifier(IdentityInsertModifier.Instance)));
        Assert.Equal("SET IDENTITY_INSERT [t] ON; INSERT INTO [t] ([id]) VALUES (1); SET IDENTITY_INSERT [t] OFF", GetSql(new InsertQuery().Into("t").Values(("id", SqlExpression.Int(1))).AddModifier(IdentityInsertModifier.Instance)));
    }

    /// <summary>
    /// Checks that on a map with triggers the returned columns are read after them through the keys, and the session asks the database for the rows of the statement alone; a map without triggers keeps the short forms
    /// </summary>
    [Fact]
    public async Task ReadsTheRowsOfTablesWithTriggers()
    {
        TriggerTableMap map = new();
        Assert.Equal("DROP TABLE IF EXISTS #zenze_inserted; SELECT [id] INTO #zenze_inserted FROM [t] WHERE 1 = 0 UNION ALL SELECT [id] FROM [t] WHERE 1 = 0; INSERT INTO [t] ([id]) OUTPUT inserted.[id] INTO #zenze_inserted ([id]) VALUES (@p0); SELECT [t].[id] FROM [t] AS [t] INNER JOIN #zenze_inserted AS [k] ON [k].[id] = [t].[id]; DROP TABLE #zenze_inserted",
            GetSql(new InsertQuery().Into(map).Value(map.Id, 1).Returning(map.Id)));

        Assert.Equal("SET IDENTITY_INSERT [t] ON; INSERT INTO [t] ([id]) VALUES (1); SELECT @@ROWCOUNT; SET IDENTITY_INSERT [t] OFF", GetSql(new InsertQuery().Into(map).Values(("id", SqlExpression.Int(1))).AddModifier(IdentityInsertModifier.Instance)));

        RecordingDbSession recorder = new();
        await using QuerySession session = new(recorder, SqlServerDialect.Instance);
        await session.ExecuteAsync(new DeleteQuery().From(map).Where(map.Id.EqualTo(1)));
        await session.ExecuteAsync(new InsertQuery().Into(map).Value(map.Id, 1));
        await session.ExecuteAsync(new DeleteQuery().From(new FixtureTableMap()).WithoutWhere());
        Assert.Equal(new[] { "DELETE FROM [t] WHERE [t].[id] = @p0; SELECT @@ROWCOUNT", "INSERT INTO [t] ([id]) VALUES (@p0); SELECT @@ROWCOUNT", "DELETE FROM [template]" }, recorder.Sql);
        await using QuerySession other = new(recorder, AnsiSqlDialect.Instance);
        await other.ExecuteAsync(new DeleteQuery().From(map).WithoutWhere());
        Assert.Equal("DELETE FROM \"t\"", recorder.Sql[^1]);
    }

    /// <summary>
    /// Checks that UPDATE and DELETE name the table by its alias, with the tables in FROM, and accept a limit without an order
    /// </summary>
    [Fact]
    public void WritesUpdatesAndDeletes()
    {
        Assert.Equal("UPDATE [o] SET [o].[total] = @p0 FROM [orders] AS [o] INNER JOIN [users] AS [u] ON [u].[id] = [o].[user_id] WHERE [u].[id] = @p1", GetSql(new UpdateQuery().Update("orders", "o").InnerJoin(("users", "u"), "id", "o.user_id").Set("o.total", 1).Where(w => w.AddComparison("u.id", 2))));
        Assert.Equal("DELETE TOP (10) FROM [logs] WHERE [old] = @p0", GetSql(new DeleteQuery().From("logs").Where(w => w.AddComparison("old", true)).Limit(10)));
        Assert.Throws<NotSupportedException>(() => GetSql(new DeleteQuery().From("logs").WithoutWhere().OrderBy("id").Limit(10)));
    }

    /// <summary>
    /// Checks that the functions are written as SQL Server has them, with the meaning they have on the other databases
    /// </summary>
    [Fact]
    public void WritesFunctions()
    {
        (ISqlExpression Expression, string Sql)[] cases =
        [
            (SqlExpression.Concat("a", "b"), "(CAST([a] AS nvarchar(max)) + CAST([b] AS nvarchar(max)))"),
            (SqlExpression.Length("a"), "(LEN(CAST([a] AS nvarchar(max)) + N'.') - 1)"),
            (SqlExpression.Substring("a", 2), "SUBSTRING([a], 2, 2147483647)"),
            (SqlExpression.Year("a"), "YEAR([a])"), (SqlExpression.Hour("a"), "DATEPART(hour, [a])"), (SqlExpression.Second("a"), "DATEPART(second, [a])"),
            (SqlExpression.CurrentTimestamp(), "SYSDATETIME()"), (SqlExpression.CurrentDate(), "CAST(SYSDATETIME() AS date)"),
            (SqlExpression.Cast("a", SqlDataType.Text), "CAST([a] AS nvarchar(max))"), (SqlExpression.Cast("a", SqlDataType.Integer), "CAST([a] AS bigint)"), (SqlExpression.Cast("a", SqlDataType.Decimal), "CAST([a] AS decimal(38, 10))"),
            (SqlExpression.Cast("a", SqlDataType.Date), "CAST([a] AS date)"), (SqlExpression.Cast("a", SqlDataType.DateTime), "CAST([a] AS datetime2)"),
            (SqlExpression.Func("ROUND", SqlExpression.Column("a")), "ROUND([a], 0)"), (SqlExpression.Func("MOD", SqlExpression.Column("a"), SqlExpression.Int(2)), "([a] % 2)"),
            (SqlExpression.Func("COALESCE", SqlExpression.Column("a"), SqlExpression.Int(2)), "COALESCE([a], 2)"),
            (SqlExpression.StringAgg("a", ", "), "STRING_AGG([a], N', ')"), (SqlExpression.StringAgg("a", "'").OrderBy("b").OrderBy("c", SortDirection.Descending), "STRING_AGG([a], N'''') WITHIN GROUP (ORDER BY [b] ASC, [c] DESC)")
        ];
        Assert.All(cases, item => Assert.Equal($"SELECT {item.Sql} FROM [t]", GetSql(new SelectQuery().Select(item.Expression).From("t"))));
        Assert.Throws<NotSupportedException>(() => GetSql(new SelectQuery().Select(SqlExpression.NthValueOver("a", 2, SqlWindow.OrderBy("b"))).From("t")));
    }

    /// <summary>
    /// Checks that the literals have the forms SQL Server reads in any language of the session
    /// </summary>
    [Fact]
    public void WritesLiterals()
    {
        SqlDialectBase dialect = SqlServerDialect.Instance;
        DateTime moment = new(2026, 1, 2, 3, 4, 5);
        Assert.Equal(new[] { "1", "0", "N'it''s'", "5", "NULL", "CAST(N'2026-01-02 03:04:05' AS datetime2)", "CAST(N'2026-01-02 03:04:05+00:00' AS datetimeoffset)", "CAST(N'2026-01-02' AS date)", "CAST(N'03:04:05' AS time)" },
            new object?[] { true, false, "it's", 5, null, moment, new DateTimeOffset(moment, TimeSpan.Zero), DateOnly.FromDateTime(moment), TimeOnly.FromDateTime(moment) }.Select(dialect.WrapValue));
        Assert.Equal("[a]]b]", dialect.WrapAlias("a]b"));
    }

    /// <summary>
    /// Checks that the parameters get a type and a size that does not change with the value, and the columns marked by the scaffold their own type, without a cast in the query
    /// </summary>
    [Fact]
    public void GivesTheParametersTheirType()
    {
        object? Convert(object? value) => SqlServerDialect.Instance.ToParameterValue(value);
        Assert.Equal(new DbParameterValue("a", DbType.String) { Size = 4000 }, Convert("a"));
        Assert.Equal(-1, (Convert(new string('x', 4001)) as DbParameterValue)?.Size);
        Assert.Equal(new DbParameterValue(5L, DbType.Int64), Convert(5u));
        Assert.Equal(new DbParameterValue(5, DbType.Int32), Convert(DayOfWeek.Friday));
        Assert.Equal(new DbParameterValue(1.25m, DbType.Decimal) { Precision = 18, Scale = 2 }, Convert(1.25m));
        Assert.Equal(new DbParameterValue(-12345678901234567.25m, DbType.Decimal) { Precision = 29, Scale = 2 }, Convert(-12345678901234567.25m));
        Assert.Equal(DbType.DateTime2, (Convert(DateTime.UtcNow) as DbParameterValue)?.DbType);
        DbParameterValue chosen = new("a", DbType.AnsiStringFixedLength) { Size = 3 };
        Assert.Same(chosen, Convert(chosen));
        Assert.Null(Convert(null));

        FixtureTableMap t = new();
        ColumnMap<string> code = new(t, "code", dbTypeName: "varchar", dbTypeOwnerSchema: "");
        ColumnMap<DateTime?> born = new(t, "born", dbTypeName: "datetime", dbTypeOwnerSchema: "");
        (string sql, Dictionary<string, object?> parameters) = new UpdateQuery().Update(t).Set(born, new DateTime(2026, 1, 2)).Set(t.Notes, null).Where(code.EqualTo("x").AddAnd(code.NotEqualTo(new string('y', 8001)))).GetQuery(SqlServerDialect.Instance);
        Assert.Equal("UPDATE [template] SET [born] = @p0, [notes] = NULL WHERE [template].[code] = @p1 AND [template].[code] <> @p2", sql);
        Assert.Equal(new (DbType, int?)[] { (DbType.DateTime, null), (DbType.AnsiString, 8000), (DbType.AnsiString, -1) }, parameters.Values.OfType<DbParameterValue>().Select(value => (value.DbType, value.Size)));
        Assert.Equal("UPDATE [template] SET [code] = [name] WHERE [template].[id] = @p0", GetSql(new UpdateQuery().Update(t).Set("code", SqlExpression.Column("name")).Where(t.Id.EqualTo(1))));
        Assert.Equal((2098, 1000), (SqlServerDialect.Instance.MaxParameterCount, SqlServerDialect.Instance.MaxInsertRowCount));
    }

    /// <summary>
    /// Gets the SQL text of a query in the SQL Server dialect
    /// </summary>
    /// <param name="query">The query</param>
    /// <returns>The SQL text</returns>
    private static string GetSql(IQuery query) => query.GetQuery(SqlServerDialect.Instance).query;

    /// <summary>
    /// Represents a table hint of another database
    /// </summary>
    private sealed class OtherHint : ITableHint
    {
        /// <inheritdoc />
        public void Append(QueryBuildContext ctx) => ctx.Sql.Append(" OTHER");
    }

    /// <summary>
    /// Represents a statement modifier of another database
    /// </summary>
    private sealed class OtherModifier : IQueryModifier;

    /// <summary>
    /// Represents the map of a table with triggers
    /// </summary>
    private sealed class TriggerTableMap : TableMapBase
    {
        /// <summary>
        /// Creates the map
        /// </summary>
        public TriggerTableMap() : base("t", null, hasTriggers: true) => Id = new ColumnMap<int>(this, "id", isPrimaryKey: true);

        /// <summary>
        /// Gets the key column
        /// </summary>
        public ColumnMap<int> Id { get; }

        /// <inheritdoc />
        protected override IEnumerable<ColumnMapBase> BuildColumns() => [Id];

        /// <inheritdoc />
        protected override IReadOnlyList<ColumnMapBase> BuildPrimaryKey() => [Id];
    }
}
