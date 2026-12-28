using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.Data.SqlClient;
using Xunit;
using Zenze.Ado;
using Zenze.Cli;
using Zenze.Migrations;
using Zenze.Migrations.SqlServer;
using Zenze.Orm;
using Zenze.Orm.SqlServer;
using Zenze.Providers.SqlServer;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;
using Zenze.Scaffolding.SqlServer;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs on a real SQL Server the crudder, the queries written by the SQL Server dialect, the migrations and the schema reader.
/// </summary>
/// <param name="db">The SQL Server shared by the collection</param>
[Collection("sqlserver")]
public sealed class SqlServerTests(SqlServerFixture db)
{
    /// <summary>
    /// Holds the columns of the table of the template crudder
    /// </summary>
    private const string TEMPLATE_COLUMNS = "(id int IDENTITY PRIMARY KEY, name nvarchar(50) NOT NULL UNIQUE, notes nvarchar(200) NULL, created_at datetime2 NOT NULL, status varchar(20) NOT NULL DEFAULT 'draft', updated_at datetime2 NOT NULL DEFAULT SYSDATETIME(), name_length AS LEN(name) PERSISTED)";

    /// <summary>
    /// Creates the data source of the server
    /// </summary>
    /// <returns>The data source</returns>
    private DbDataSource CreateDataSource() => SqlClientFactory.Instance.CreateDataSource(db.ConnectionString);

    /// <summary>
    /// Gives the same results as the other databases for the parts of a date, the casts to portable types and the LIKE on escaped text, and for the texts with NULL and trailing spaces
    /// </summary>
    [Fact]
    public async Task RunsPortableFunctions()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await PortableFunctionsScenario.RunAsync(session, "datetime2");

        ISqlExpression spaced = SqlExpression.Value("ab  ");
        SelectQuery textsQuery = new SelectQuery().Select(SqlExpression.Length(spaced), SqlExpression.Concat(spaced, SqlExpression.Value(5)), SqlExpression.Concat(spaced, SqlExpression.Raw("NULL")), SqlExpression.Substring(SqlExpression.Value("abcdef"), 3), SqlExpression.Mod(SqlExpression.Value(7), SqlExpression.Value(4)));
        object?[] texts = (await session.GetRowsAsync<object?[]>(textsQuery, reader => [.. Enumerable.Range(0, 5).Select(index => reader.IsDBNull(index) ? null : reader.GetValue(index))])).Single();
        Assert.Equal(4L, Convert.ToInt64(texts[0]));
        Assert.Equal(new object?[] { "ab  5", null, "cdef", 3 }, texts.Skip(1));
        Assert.True((DateTime.UtcNow - await session.GetScalarAsync<DateTime>(new SelectQuery().Select(SqlExpression.CurrentTimestamp()))).Duration() < TimeSpan.FromDays(1));
    }

    /// <summary>
    /// Prepares on the server the commands that ask for it, by the choice of the query or of the session, also in a batch, with a value of every type.
    /// </summary>
    [Fact]
    public async Task PreparesTheCommandsThatAskForIt()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await PrepareScenario.RunAsync(session);

        object[] values = ["a", 'c', new string('x', 5000), true, (byte)1, (sbyte)-1, (short)2, (ushort)3, 4, 5u, 6L, 7UL, 1.5f, 2.5d, 12.345m, decimal.MaxValue, new DateTime(2026, 1, 2).AddTicks(1234567), DateTimeOffset.UtcNow, new DateOnly(2026, 1, 2), new TimeOnly(3, 4, 5), TimeSpan.FromMinutes(6), Guid.NewGuid(), new byte[] { 1, 2 }, new byte[9000], DayOfWeek.Friday];
        foreach (object value in values)
        {
            Assert.Equal(1, await session.GetScalarAsync<int>(new SelectQuery().Select(SqlExpression.Int(1)).Where(new PredicateCollection().AddComparison(SqlExpression.Value(value), value)).SetPrepared(true)));
        }
    }

    /// <summary>
    /// Writes generated entities with assigned composite keys and no database value effects
    /// </summary>
    [Fact]
    public async Task WritesWithoutDatabaseValueEffects()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        Assert.True(session.CanBatch);
        await ColumnMetadataScenario.RunAsync(session, new SqlServerSchemaReader(tableNames: ["effect_plain"]));
    }

    /// <summary>
    /// Checks that hostile texts used as values, names, aliases and tags are stored and read back as they are, and the table is not dropped.
    /// </summary>
    [Fact]
    public async Task HostileTextIsDataAndNotSql()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await InjectionScenario.RunAsync(session);
        Assert.Equal("a] b' [c", (await session.GetRowsAsync(new SelectQuery().Select(SqlExpression.Int(1).As("a] b' [c")), reader => reader.GetName(0))).Single());
    }

    /// <summary>
    /// Checks that the crudder inserts with OUTPUT, one entity, more in a batch and with multi-row INSERTs split at 1,000 rows, reads back key, defaults and the computed column, updates, writes a chosen identity key and loads rows with the bulk copy.
    /// </summary>
    [Fact]
    public async Task CrudderWorks()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS template; CREATE TABLE template " + TEMPLATE_COLUMNS);
        RecordingHook hook = new();
        FixtureCrudder crudder = new CrudderFactory(session, hooks: [hook]).Create<FixtureCrudder>();

        FixtureEntity entity = new() { Name = "abc", CreatedAt = new DateTime(2026, 1, 1).AddTicks(1234567) };
        Assert.Equal(1, await crudder.InsertAsync(entity));
        Assert.Equal((1, FixtureEnums.Status.Draft, 3), (entity.Id, entity.Status, entity.NameLength));
        Assert.NotEqual(default, entity.UpdatedAt);
        Assert.Equal(1L, await crudder.CountWhereAsync(crudder.Table.CreatedAt.EqualTo(entity.CreatedAt)));
        entity.Name = "abcd";
        entity.Notes = null;
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        Assert.Equal(4, entity.NameLength);

        List<FixtureEntity> many = [.. new[] { "x", "yy" }.Select(name => new FixtureEntity { Name = name, CreatedAt = new DateTime(2026, 1, 2) })];
        Assert.Equal(2, await crudder.InsertManyAsync(many));
        Assert.Equal(new[] { 2, 3 }, many.Select(item => item.Id));
        Assert.Equal(4, hook.Changes.Count);
        Assert.Equal(1, await crudder.DeleteAsync(many[1]));
        Assert.Equal(0, await crudder.DeleteAsync(many[1]));

        //inserisco più righe di quante ne accetta un INSERT, poi con la copia massiva, anche con NULL e con le chiavi scelte
        Assert.Equal(1500, await crudder.BulkInsertAsync(Enumerable.Range(0, 1500).Select(index => new FixtureEntity { Name = "bulk" + index, CreatedAt = new DateTime(2026, 1, 3) })));
        Assert.Equal(2, await crudder.BulkCopyAsync([new FixtureEntity { Name = "copy1", Notes = null, CreatedAt = new DateTime(2026, 1, 4), Status = FixtureEnums.Status.Published }, new FixtureEntity { Name = "copy2", Notes = "n", CreatedAt = new DateTime(2026, 1, 4), Status = FixtureEnums.Status.Published }]));
        Assert.Equal(1, await crudder.BulkCopyAsync([new FixtureEntity { Id = 20000, Name = "copy3", CreatedAt = new DateTime(2026, 1, 4) }]));
        Assert.Equal("copy3", (await crudder.SelectByPrimaryKeyAsync(20000))?.Name);
        Assert.Equal(2L, await crudder.CountWhereAsync(crudder.Table.Status.EqualTo(FixtureEnums.Status.Published)));
        await Assert.ThrowsAnyAsync<DbException>(() => crudder.BulkCopyAsync([new FixtureEntity { Name = "copy4", CreatedAt = new DateTime(2026, 1, 4) }, new FixtureEntity { Name = "copy1", CreatedAt = new DateTime(2026, 1, 4) }]));
        Assert.Equal(0L, await crudder.CountWhereAsync(crudder.Table.Name.EqualTo("copy4")));

        //scrivo una chiave scelta, che il database altrimenti rifiuta, e poi una generata
        await Assert.ThrowsAnyAsync<DbException>(() => crudder.InsertAsync(new FixtureEntity { Id = 30000, Name = "identity", CreatedAt = new DateTime(2026, 1, 5) }));
        FixtureEntity chosen = new() { Id = 30000, Name = "identity", CreatedAt = new DateTime(2026, 1, 5) };
        Assert.Equal(1, await crudder.InsertIdentityAsync(chosen));
        Assert.Equal((30000, 8), (chosen.Id, chosen.NameLength));
        FixtureEntity next = new() { Name = "next", CreatedAt = new DateTime(2026, 1, 5) };
        await crudder.InsertAsync(next);
        Assert.Equal(30001, next.Id);
        Assert.Equal(1, await session.ExecuteAsync(new InsertQuery().Into("template").Values(("id", SqlExpression.Int(40000)), ("name", SqlExpression.Raw("'raw'")), ("created_at", SqlExpression.CurrentTimestamp())).AddModifier(IdentityInsertModifier.Instance)));

        //leggo una pagina, la prima riga e se esiste, e rifiuto l'Ignore senza chiave, che SQL Server non ha
        Assert.Equal(new[] { "x", "bulk0" }, (await crudder.SelectAllAsync(limit: 2, offset: 1)).Select(row => row.Name));
        Assert.Equal(40000, (await crudder.SelectAllAsync(limit: 1, orderBy: [(crudder.Table.Id, SortDirection.Descending)])).Single().Id);
        Assert.True(await crudder.ExistsWhereAsync(crudder.Table.Name.EqualTo("copy1")));
        await Assert.ThrowsAsync<NotSupportedException>(() => crudder.InsertIgnoreAsync(new FixtureEntity { Name = "copy1", CreatedAt = new DateTime(2026, 1, 5) }));

        await session.ExecuteAsync("DELETE FROM template");
        await BatchScenario.RunAsync(session);
        await RowMappingScenario.RunAsync(session);
    }

    /// <summary>
    /// Checks that the dialect writes the upsert as a MERGE, OUTPUT, paging, combined queries, locks and hints in one list, UPDATE and DELETE with joins and limits, GROUPING SETS, CTEs and STRING_AGG as SQL Server runs them.
    /// </summary>
    [Fact]
    public async Task QueriesRun()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS items; CREATE TABLE items (id int NOT NULL CONSTRAINT pk_items PRIMARY KEY, kind varchar(10) NOT NULL, name nvarchar(20) NOT NULL, qty int NOT NULL, born date NULL, data varbinary(10) NULL)");
        await session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 1), ("kind", "a"), ("name", "x"), ("qty", 1), ("data", null)).NextRow().Values(("id", 2), ("kind", "a"), ("name", "y"), ("qty", 2), ("data", null)).NextRow().Values(("id", 3), ("kind", "b"), ("name", "z"), ("qty", 3), ("data", null)));

        //aggiorno una riga e ne inserisco una, anche con una colonna di soli NULL, rileggendole; poi salto la riga che c'è già, anche dalle righe di una query
        InsertQuery upsertQuery = new InsertQuery().Into("items").Values(("id", 3), ("kind", "b"), ("name", "z2"), ("qty", 4), ("born", null)).NextRow().Values(("id", 4), ("kind", "c"), ("name", "w"), ("qty", 5), ("born", null)).OnConflictUpdate(["id"], "name", "qty").Returning("id", "name");
        Assert.Equal(new[] { "3z2", "4w" }, (await session.GetRowsAsync(upsertQuery, reader => $"{reader.GetInt32(0)}{reader.GetString(1)}")).Order());
        Assert.Equal(0, await session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 4), ("kind", "c"), ("name", "no"), ("qty", 0)).OnConflictIgnore("id")));
        SelectQuery copyQuery = new SelectQuery().Select(SqlExpression.Add(SqlExpression.Column("id"), SqlExpression.Value(1)), SqlExpression.Column("kind"), SqlExpression.Column("name"), SqlExpression.Column("qty")).From("items").Where(new PredicateCollection().AddComparison("id", 3, Operator.GreaterThanOrEqual));
        Assert.Equal(1, await session.ExecuteAsync(new InsertQuery().Into("items").Select(copyQuery, "id", "kind", "name", "qty").OnConflictIgnore("id")));
        await Assert.ThrowsAnyAsync<DbException>(() => session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 90), ("kind", "c"), ("name", "a"), ("qty", 0)).NextRow().Values(("id", 90), ("kind", "c"), ("name", "b"), ("qty", 0)).OnConflictIgnore("id")));

        //pagino, combino query ordinate e limito il risultato
        Assert.Equal(new[] { "ya", "z2b" }, await session.GetRowsAsync(new SelectQuery().Select(SqlExpression.Concat("name", "kind").As("label")).From("items").OrderBy("id").Limit(2).Offset(1), reader => reader.GetString(0)));
        SelectQuery lastQuery = new SelectQuery().Select("id").From("items").OrderBy("id", SortDirection.Descending).Limit(1);
        SelectQuery combinedQuery = new SelectQuery().Select("id").From("items").Where(new PredicateCollection().AddComparison("id", 1)).UnionAll(lastQuery).UnionAll(new SelectQuery().Select("id").From("items").Where(new PredicateCollection().AddComparison("id", 2))).OrderBy("id", SortDirection.Descending).Limit(2);
        Assert.Equal(new[] { 5, 2 }, await session.GetRowsAsync(combinedQuery, reader => reader.GetInt32(0)));
        Assert.Empty(await session.GetRowsAsync(new SelectQuery().Select("id").From("items").Limit(0).Offset(3), reader => reader.GetInt32(0)));

        Assert.Equal(4, (await session.GetRowsAsync(new SelectQuery().Select("id").From("items").Where(w => w.AddComparison("id", 1)).UnionAll(new SelectQuery().Select("id").From("items").Where(w => w.AddComparison("id", 4, Operator.LessThan)).OrderBy("id")), reader => reader.GetInt32(0))).Count);

        //aggiorno e cancello con join, alias e limite
        Assert.Equal(2, await session.ExecuteAsync(new UpdateQuery().Update("items", "i").InnerJoin(("items", "j"), "id", "i.id").Set("i.qty", SqlExpression.Add(SqlExpression.Column("j.qty"), SqlExpression.Value(10))).Where(w => w.AddComparison("j.kind", "a"))));
        Assert.Equal(1, await session.ExecuteAsync(new UpdateQuery().Update("items", "i").Set("name", "one").Where(w => w.AddComparison("i.kind", "a")).Limit(1)));
        Assert.Equal(1, await session.ExecuteAsync(new DeleteQuery().From("items", "i").Where(w => w.AddComparison("i.id", 5))));
        Assert.Equal(1, await session.ExecuteAsync(new DeleteQuery().From("items").Where(w => w.AddComparison("id", 4, Operator.GreaterThanOrEqual)).Limit(1)));

        //raggruppo con i totali, concateno e uso una CTE ricorsiva
        SelectQuery totalsQuery = new SelectQuery().Select("kind").Select(SqlExpression.Sum("qty").As("total"), SqlExpression.Grouping("kind").As("is_total")).From("items").GroupingSets(["kind"], []).OrderBy("is_total").OrderBy("kind");
        Assert.Equal(new (string?, int)[] { ("a", 23), ("b", 4), (null, 27) }, await session.GetRowsAsync(totalsQuery, reader => (reader.IsDBNull(0) ? null : reader.GetString(0), reader.GetInt32(1))));
        Assert.Equal(new[] { "2; 1", "3" }, await session.GetRowsAsync(new SelectQuery().Select(SqlExpression.StringAgg("id", "; ").OrderBy("id", SortDirection.Descending).As("ids")).From("items").GroupBy("kind").OrderBy("kind"), reader => reader.GetString(0)));
        SelectQuery numbersQuery = new SelectQuery().Select(SqlExpression.Int(1)).UnionAll(new SelectQuery().SelectRaw("n + 1").From("numbers").Where(w => w.AddComparison("n", 3, Operator.LessThan)));
        Assert.Equal(new[] { 1, 2, 3 }, await session.GetRowsAsync(new SelectQuery().WithRecursive("numbers", numbersQuery, "n").Select("n").From("numbers"), reader => reader.GetInt32(0)));
        Assert.Equal(3L, await session.GetScalarAsync<long>(new SelectQuery().Select("id").From("items").AddTableHint("items", TableHint.NoLock()).OrderBy("id").CreateCountQuery()));

        //blocco le righe da un'altra sessione: chi salta le righe bloccate legge le altre, chi non aspetta riceve un errore, anche con l'hint di un indice
        await using QuerySession holder = new(source, SqlServerDialect.Instance);
        await holder.RunInTransactionAsync(async ct =>
        {
            await holder.GetRowsAsync(new SelectQuery().Select("id").From("items").Where(w => w.AddComparison("id", 1)).ForUpdate(), reader => reader.GetInt32(0), ct);
            SelectQuery freeQuery = new SelectQuery().Select("i.id").From("items", "i").AddTableHint("i", TableHint.Index("pk_items")).OrderBy("i.id");
            await session.RunInTransactionAsync(async token => Assert.Equal(new[] { 2, 3 }, await session.GetRowsAsync(freeQuery.Clone().ForUpdate(LockWait.SkipLocked), reader => reader.GetInt32(0), token)), cancellationToken: ct);
            await Assert.ThrowsAnyAsync<DbException>(() => session.GetRowsAsync(freeQuery.Clone().ForUpdate(LockWait.NoWait), reader => reader.GetInt32(0), ct));
            Assert.Equal(3, (await session.GetRowsAsync(freeQuery.Clone().ForShare(LockWait.SkipLocked), reader => reader.GetInt32(0), ct)).Count);
        });
        await session.ExecuteAsync("DROP TABLE items");
    }

    /// <summary>
    /// Checks that the migrations divide the scripts on GO, undo a script whose last part fails, wait for the application lock held by another instance and refuse a schema.
    /// </summary>
    [Fact]
    public async Task MigrationsApplyTheScripts()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS _ms_migration, mig_items; DROP VIEW IF EXISTS mig_view; DROP TABLE IF EXISTS _go_migration, mig_go");
        await MigrationScenario.RunAsync(session, options => options.UseSqlServer(), "_ms_migration", "mig_items");

        string directory = Directory.CreateTempSubdirectory("zenze-go-").FullName;
        try
        {
            MigrationRunner runner = new(new MigrationOptions { Directory = directory, TableName = "_go_migration", LockName = "held_migration", LockTimeout = TimeSpan.FromSeconds(1) }.UseSqlServer());
            await File.WriteAllTextAsync(Path.Combine(directory, "1_view.sql"), "CREATE TABLE mig_go (id int PRIMARY KEY, name varchar(40))\r\nGO\r\nCREATE VIEW mig_view AS SELECT id FROM mig_go\r\nGO\r\nINSERT INTO mig_go VALUES (1, 'a\r\nGO\r\nb')\r\nGO");
            Assert.Equal(1, await runner.ApplyAsync(new MigrationTarget("test", session)));
            Assert.Equal(1L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM mig_view"));
            await File.WriteAllTextAsync(Path.Combine(directory, "2_fails.sql"), "ALTER TABLE mig_go ADD extra int\nGO\nINSERT INTO mig_go_missing VALUES (1)");
            await Assert.ThrowsAnyAsync<DbException>(() => runner.ApplyAsync(new MigrationTarget("test", session)));
            Assert.Null(await session.GetScalarAsync<int?>("SELECT COL_LENGTH('mig_go', 'extra')"));
            await Assert.ThrowsAsync<NotSupportedException>(() => runner.ApplyAsync(new MigrationTarget("test", session) { Schema = "other" }));

            //con il lock tenuto da un'altra sessione la migrazione aspetta fino al tempo massimo e si ferma
            await using QuerySession holder = new(source, SqlServerDialect.Instance);
            await holder.ExecuteAsync("EXEC sp_getapplock @Resource = 'held_migration', @LockMode = 'Exclusive', @LockOwner = 'Session'");
            await Assert.ThrowsAsync<MigrationException>(() => runner.ApplyAsync(new MigrationTarget("test", session)));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Checks that the schema reader reads identity, computed, rowversion, varchar, alias and temporal columns, descriptions, composite keys, foreign keys to other schemas and triggers, and refuses a type without a .NET one.
    /// </summary>
    [Fact]
    public async Task SchemaReaderReadsTheCatalog()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await session.ExecuteAsync("IF SCHEMA_ID('ms_shared') IS NULL EXEC('CREATE SCHEMA ms_shared')");
        await session.ExecuteAsync("CREATE TYPE dbo.ms_code FROM varchar(10)");
        await session.ExecuteAsync("CREATE TABLE ms_shared.region (id int PRIMARY KEY); CREATE TABLE ms_order (id bigint IDENTITY PRIMARY KEY, code ms_code NOT NULL, region_id int NULL REFERENCES ms_shared.region (id), total decimal(10, 2) NOT NULL DEFAULT 0, doubled AS total * 2, version rowversion, token uniqueidentifier NOT NULL, born datetime NULL, opens time(3) NULL, flag bit NOT NULL, small tinyint NOT NULL, valid_from datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL, valid_to datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL, PERIOD FOR SYSTEM_TIME (valid_from, valid_to)) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = dbo.ms_order_history))");
        await session.ExecuteAsync("CREATE TABLE ms_line (order_id bigint NOT NULL REFERENCES ms_order (id), line smallint NOT NULL, place geography NULL, PRIMARY KEY (order_id, line))");
        await session.ExecuteAsync("CREATE TRIGGER ms_order_trigger ON ms_order AFTER UPDATE AS SET NOCOUNT ON");
        await session.ExecuteAsync("EXEC sp_addextendedproperty 'MS_Description', 'Ordini', 'SCHEMA', 'dbo', 'TABLE', 'ms_order'; EXEC sp_addextendedproperty 'MS_Description', 'Codice', 'SCHEMA', 'dbo', 'TABLE', 'ms_order', 'COLUMN', 'code'");
        try
        {
            TableSchema order = Assert.Single((await new SqlServerSchemaReader(["ms_order.token"], tableNames: ["ms_order", "ms_order_history"]).GetSchemaAsync(session)).Tables);
            Assert.Equal(("Ordini", true), (order.Comment, order.HasTriggers));
            Assert.Equal(new[] { typeof(long), typeof(string), typeof(int), typeof(decimal), typeof(decimal), typeof(byte[]), typeof(Guid), typeof(DateTime), typeof(TimeOnly), typeof(bool), typeof(byte), typeof(DateTime), typeof(DateTime) }, order.Columns.Select(column => column.ClrType));
            Dictionary<string, ColumnSchema> columns = order.Columns.ToDictionary(column => column.Name);
            Assert.Equal(("varchar(10)", "varchar", "", "Codice"), (columns["code"].DatabaseType, columns["code"].DbTypeName, columns["code"].DbTypeOwnerSchema, columns["code"].Comment));
            Assert.Equal(("datetime", "rowversion", "decimal(10, 2)"), (columns["born"].DbTypeName, columns["version"].DatabaseType, columns["total"].DatabaseType));
            Assert.Equal(new[] { "doubled", "version", "valid_from", "valid_to" }, order.Columns.Where(column => column.IsGenerated).Select(column => column.Name));
            Assert.Equal(("id", true, false), (order.Columns.Single(column => column.IsAutoIncrement).Name, columns["total"].IsSetOnInsert, columns["flag"].IsSetOnInsert));
            ForeignKeySchema foreignKey = Assert.Single(order.ForeignKeys);
            Assert.Equal(("region", "ms_shared", "region_id"), (foreignKey.ReferencedTable, foreignKey.ReferencedSchema, foreignKey.Columns[0]));
            Assert.Equal("region", Assert.Single((await new SqlServerSchemaReader(schemaName: "ms_shared").GetSchemaAsync(session)).Tables).Name);
            await Assert.ThrowsAsync<NotSupportedException>(() => new SqlServerSchemaReader(tableNames: ["ms_line"]).GetSchemaAsync(session));
            await session.ExecuteAsync("ALTER TABLE ms_line DROP COLUMN place");

            //due tabelle che si cambiano a vicenda in cascata, una con un trigger, non fermano la lettura e contano entrambe
            await session.ExecuteAsync("CREATE TABLE ms_first (id int PRIMARY KEY, code int NOT NULL UNIQUE, second_id int NULL); CREATE TABLE ms_second (id int PRIMARY KEY, first_code int NULL REFERENCES ms_first (code) ON UPDATE CASCADE); ALTER TABLE ms_first ADD FOREIGN KEY (second_id) REFERENCES ms_second (id) ON DELETE CASCADE");
            await session.ExecuteAsync("CREATE TRIGGER ms_second_trigger ON ms_second AFTER UPDATE AS SET NOCOUNT ON");
            Assert.All((await new SqlServerSchemaReader(tableNames: ["ms_first", "ms_second"]).GetSchemaAsync(session)).Tables, table => Assert.True(table.HasTriggers));
            await session.ExecuteAsync("DECLARE @sql nvarchar(max) = (SELECT 'ALTER TABLE ms_first DROP CONSTRAINT ' + QUOTENAME(name) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID('ms_first')); EXEC (@sql); DROP TABLE ms_second, ms_first");

            TableSchema line = Assert.Single((await new SqlServerSchemaReader(tableNames: ["ms_line"]).GetSchemaAsync(session)).Tables);
            Assert.Equal((false, "order_id,line"), (line.HasTriggers, string.Join(",", line.PrimaryKey)));
        }
        finally
        {
            await session.ExecuteAsync("ALTER TABLE ms_order SET (SYSTEM_VERSIONING = OFF); DROP TABLE ms_line, ms_order, ms_order_history, ms_shared.region; DROP TYPE dbo.ms_code; DROP SCHEMA ms_shared");
        }
    }

    /// <summary>
    /// Checks that the code the command generates for tables with triggers that count their own rows, a varchar key, a key generated as a GUID and a datetime column compiles and runs: the rows are read back after the triggers,
    /// the counts leave out the rows the triggers write, the varchar and datetime columns are compared with their own type, and the hooks receive the plain key.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderRunsOnTablesWithTriggers()
    {
        await using DbDataSource source = CreateDataSource();
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE gen_log (id int IDENTITY PRIMARY KEY, note varchar(20) NOT NULL); CREATE TABLE gen_user (email varchar(80) COLLATE SQL_Latin1_General_CP1_CI_AS PRIMARY KEY, stamp int NULL, seen datetime NULL); CREATE TABLE gen_ticket (id uniqueidentifier NOT NULL DEFAULT NEWSEQUENTIALID() PRIMARY KEY, email varchar(80) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL REFERENCES gen_user (email), stamp int NULL); CREATE TABLE gen_counter (id int IDENTITY PRIMARY KEY, name nvarchar(20) NOT NULL, stamp int NULL)");
        await session.ExecuteAsync("CREATE TABLE gen_parent (id int PRIMARY KEY, name varchar(20) COLLATE Latin1_General_100_CI_AS_SC_UTF8 NOT NULL); CREATE TABLE gen_child (id int PRIMARY KEY, parent_id int NOT NULL REFERENCES gen_parent (id) ON DELETE CASCADE); CREATE TABLE gen_value (id int PRIMARY KEY, born date NOT NULL, opens time NOT NULL, total decimal(12, 4) NOT NULL, data varbinary(20) NOT NULL, token uniqueidentifier NOT NULL, seen datetimeoffset NOT NULL, flag bit NOT NULL)");
        await session.ExecuteAsync("CREATE TRIGGER gen_child_trigger ON gen_child AFTER DELETE AS INSERT INTO gen_log (note) VALUES ('c'), ('d')");
        foreach (string table in new[] { "gen_user", "gen_ticket", "gen_counter" })
        {
            string key = table == "gen_user" ? "email" : "id";
            await session.ExecuteAsync($"CREATE TRIGGER {table}_trigger ON {table} AFTER INSERT, UPDATE, DELETE AS BEGIN IF TRIGGER_NESTLEVEL() > 1 RETURN; INSERT INTO gen_log (note) VALUES ('a'), ('b'); UPDATE {table} SET stamp = COALESCE(stamp, 0) + 1 WHERE {key} IN (SELECT {key} FROM inserted) END");
        }
        string directory = Directory.CreateTempSubdirectory("zenze-gen-").FullName;
        try
        {
            ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "sqlserver", "--connection", db.ConnectionString, "--output", directory, "--namespace", "Ms.Data", "--exclude-table", "gen_log"], null);
            DatabaseSchema schema = await new SqlServerSchemaReader(tableNames: ["gen_user", "gen_ticket", "gen_counter", "gen_parent", "gen_child", "gen_value"]).GetSchemaAsync(session);
            IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Ms.Data")).CreateFiles(schema);
            Assert.Equal(0, await ScaffoldRunner.RunAsync(arguments, new StringWriter()));
            Assert.Contains("hasTriggers: true", await File.ReadAllTextAsync(Path.Combine(directory, "TableMaps", "GenUserTableMap.g.cs")));

            const string RUNNER = """
                using System;
                using System.Collections.Generic;
                using System.Linq;
                using System.Threading.Tasks;
                using Ms.Data.Crudders;
                using Ms.Data.Entities;
                using Zenze.Orm;
                using Zenze.Orm.SqlServer;
                using Zenze.Queries.Clauses;
                using Zenze.Queries.Modifiers;
                using Zenze.Queries.Sessions;
                using Zenze.Queries.Statements;
                using Zenze.Queries.Predicates;

                public static class TriggerRunner
                {
                    public static async Task<string> RunAsync(QuerySession session, ICrudderHook hook)
                    {
                        CrudderFactory crudders = new(session, hooks: [hook]);
                        GenUserCrudder users = crudders.Create<GenUserCrudder>();
                        DateTime seen = new(2026, 1, 2, 3, 4, 5, 677);
                        GenUser anna = new() { Email = "anna@x.it", Seen = seen };
                        int inserted = await users.InsertAsync(anna);
                        string insertedText = $"{inserted} {anna.Stamp}";
                        GenUser read = (await users.SelectWhereAsync(users.Table.Seen.EqualTo(seen))).Single();
                        long sameDate = await users.CountWhereAsync(users.Table.Seen.EqualTo(read.Seen));
                        anna.Seen = null;
                        int updated = await users.UpdateAsync(anna);
                        GenUser missing = new() { Email = "nobody@x.it", Stamp = 1 };
                        int missed = await users.UpdateAsync(missing);

                        GenTicketCrudder tickets = crudders.Create<GenTicketCrudder>();
                        GenTicket[] many = [new() { Email = anna.Email }, new() { Email = anna.Email }];
                        int batched = await tickets.InsertManyAsync(many);
                        int related = (await users.GetRelatedGenTicketListByEmailAsync([anna, missing])).Sum(group => group.Count());
                        int bulk = await tickets.BulkInsertAsync([new GenTicket { Email = anna.Email }, new GenTicket { Email = anna.Email }, new GenTicket { Email = anna.Email }]);
                        int copied = await tickets.BulkCopyAsync([new GenTicket { Email = anna.Email }]);
                        int deleted = await tickets.DeleteAsync(many[0]);
                        int deletedAgain = await tickets.DeleteAsync(many[0]);

                        GenCounterCrudder counters = crudders.Create<GenCounterCrudder>();
                        GenCounter counter = new() { Id = 50, Name = "c" };
                        int identity = await counters.InsertIdentityAsync(counter);

                        GenParentCrudder parents = crudders.Create<GenParentCrudder>();
                        await parents.InsertAsync(new GenParent { Id = 1, Name = "λ" });
                        await crudders.Create<GenChildCrudder>().InsertAsync(new GenChild { Id = 1, ParentId = 1 });
                        GenParent parent = (await parents.SelectWhereAsync(parents.Table.Name.EqualTo("λ"))).Single();
                        int cascaded = await parents.DeleteAsync(parent);

                        GenValueCrudder values = crudders.Create<GenValueCrudder>();
                        GenValue CreateValue(int id) => new() { Id = id, Born = new DateOnly(2026, 1, 2), Opens = new TimeOnly(3, 4, 5), Total = 12.3456m, Data = [1, 2, 3], Token = new Guid("11111111-2222-3333-4444-555555555555"), Seen = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)), Flag = true };
                        await values.InsertAsync(CreateValue(1));
                        await values.BulkCopyAsync([CreateValue(2)]);
                        List<string> texts = [.. (await values.SelectAllAsync()).Select(value => $"{value.Born:yyyyMMdd} {value.Opens:HHmmss} {value.Total == 12.3456m} {string.Join(",", value.Data)} {value.Token} {value.Seen.Offset.TotalHours} {value.Flag}")];
                        return $"insert {insertedText} date {sameDate} update {updated} {anna.Stamp} missed {missed} batch {batched} {many.All(ticket => ticket.Id != Guid.Empty && ticket.Stamp == 1)} related {related} bulk {bulk} copied {copied} delete {deleted} {deletedAgain} identity {identity} {counter.Id} {counter.Stamp} parent {parent.Name} {cascaded} values {texts.Distinct().Count()} {texts[0]}";
                    }
                }
                """;
            string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
            CSharpCompilation compilation = CSharpCompilation.Create("TriggerModels", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(RUNNER)), assemblies.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            using MemoryStream stream = new();
            EmitResult emitted = compilation.Emit(stream);
            Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
            MethodInfo run = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(stream.ToArray())).GetType("TriggerRunner")?.GetMethod("RunAsync") ?? throw new InvalidOperationException("The runner was not compiled");
            RecordingHook hook = new();
            string result = await (Task<string>)(run.Invoke(null, [session, hook]) ?? throw new InvalidOperationException("The runner returned nothing"));
            Assert.Equal("insert 1 1 date 1 update 1 2 missed 0 batch 2 True related 2 bulk 3 copied 1 delete 1 0 identity 1 50 1 parent λ 1 values 1 20260102 030405 True 1,2,3 11111111-2222-3333-4444-555555555555 2 True", result);
            Assert.Equal("anna@x.it", hook.Changes[0].PrimaryKey[0]);

            //la ricerca su una colonna varchar usa l'indice: il piano cerca la chiave invece di leggere tutta la tabella
            (string query, Dictionary<string, object?> parameters) = new SelectQuery().Select("stamp").From("gen_user").Where(new PredicateCollection().AddComparison("email", new ColumnMap<string>(new FixtureTableMap(), "email", dbTypeName: "varchar", dbTypeOwnerSchema: "").GetDbValue("anna@x.it"))).GetQuery(session.Dialect);
            await session.GetRowsAsync(query, reader => 0, parameters);
            string plan = await session.GetScalarAsync<string>("SELECT TOP (1) CAST(p.query_plan AS nvarchar(max)) FROM sys.dm_exec_query_stats AS q CROSS APPLY sys.dm_exec_sql_text(q.sql_handle) AS t CROSS APPLY sys.dm_exec_query_plan(q.plan_handle) AS p WHERE t.text LIKE '%SELECT _stamp_ FROM _gen_user_%' ORDER BY q.last_execution_time DESC") ?? "";
            Assert.Contains("Clustered Index Seek", plan);
            Assert.DoesNotContain("CONVERT_IMPLICIT", plan);
        }
        finally
        {
            Directory.Delete(directory, true);
            await session.ExecuteAsync("DROP TABLE gen_ticket, gen_user, gen_counter, gen_child, gen_parent, gen_value, gen_log");
        }
    }

    /// <summary>
    /// Checks that a column of a type without a .NET one stops the scaffold with an error that says how to leave it out, and the column or its table can be left out.
    /// </summary>
    [Fact]
    public async Task LeavesOutColumnsOfUnsupportedTypes()
    {
        await using (DbDataSource serverSource = CreateDataSource())
        {
            await using QuerySession server = new(serverSource, SqlServerDialect.Instance);
            await server.ExecuteAsync("CREATE DATABASE ex_scaffold");
        }
        string connectionString = new SqlConnectionStringBuilder(db.ConnectionString) { InitialCatalog = "ex_scaffold" }.ConnectionString;
        await using DbDataSource source = SqlClientFactory.Instance.CreateDataSource(connectionString);
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await ExclusionScenario.RunAsync(session, "sqlserver", connectionString, "geography");
        await ExclusionScenario.RunExternalAsync(session, "sqlserver", connectionString, "geography");
    }

    /// <summary>
    /// Checks that the generated code writes with the upsert by key, refuses to change a row changed by someone else after it was read, reads one row at a time, views and objects from JSON; the command tells when the code does not match the database.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderUpsertsChecksTheVersionAndStreams()
    {
        await using (DbDataSource serverSource = CreateDataSource())
        {
            await using QuerySession server = new(serverSource, SqlServerDialect.Instance);
            await server.ExecuteAsync("CREATE DATABASE wr_scaffold");
        }
        string connectionString = new SqlConnectionStringBuilder(db.ConnectionString) { InitialCatalog = "wr_scaffold" }.ConnectionString;
        await using DbDataSource source = SqlClientFactory.Instance.CreateDataSource(connectionString);
        await using QuerySession session = new(source, SqlServerDialect.Instance);
        await GeneratedWritesScenario.RunAsync(session, "sqlserver", connectionString, "INT IDENTITY PRIMARY KEY", "AS (qty * 2)", "rowversion", "CREATE TRIGGER wr_auto_trigger ON wr_auto AFTER INSERT, UPDATE AS BEGIN IF TRIGGER_NESTLEVEL() = 1 UPDATE wr_auto SET touched = 1 WHERE id IN (SELECT id FROM inserted) END");
        await GeneratedReadsScenario.RunAsync(session, "sqlserver", connectionString, "NVARCHAR(MAX)");
    }

    /// <summary>
    /// Checks that every isolation level reaches the server, the next transaction without a level has the default again, and an action with a level joins only a transaction with the same level.
    /// </summary>
    [Fact]
    public async Task TransactionsUseTheIsolationLevelAsked()
    {
        await using DbDataSource source = CreateDataSource();
        await IsolationLevelScenario.RunJoinsAsync(source);

        //leggo dal server il livello della sessione, che sys.dm_exec_sessions dà come numero: 1 read uncommitted, 2 read committed, 3 repeatable read, 4 serializable
        await using DbSession session = new(source);
        foreach ((IsolationLevel isolationLevel, int expected) in new[] { (IsolationLevel.ReadUncommitted, 1), (IsolationLevel.Serializable, 4), (IsolationLevel.Unspecified, 2), (IsolationLevel.RepeatableRead, 3), (IsolationLevel.ReadCommitted, 2) })
        {
            int level = 0;
            await session.RunInTransactionAsync(async ct => level = await session.GetScalarAsync<int>("SELECT transaction_isolation_level FROM sys.dm_exec_sessions WHERE session_id = @@SPID", cancellationToken: ct), new TransactionOptions { IsolationLevel = isolationLevel });
            Assert.Equal(expected, level);
        }
    }

    /// <summary>
    /// Checks that a transaction waits for a lock as long as it asks and the wait is put back when it ends, also on the pooled connection.
    /// </summary>
    [Fact]
    public async Task TransactionWaitsForALockAsLongAsItAsks()
    {
        await using DbDataSource source = CreateDataSource();
        await LockWaitScenario.RunAsync(source, SqlServerDialect.Instance, "SELECT @@LOCK_TIMEOUT", "1000");
    }

    /// <summary>
    /// Checks that the actions registered before the commit run inside the transaction, in order and until none is left, and a failure commits nothing.
    /// </summary>
    [Fact]
    public async Task ActionsRunBeforeTheCommit()
    {
        await using DbDataSource source = CreateDataSource();
        await BeforeCommitScenario.RunAsync(source, SqlServerDialect.Instance, "CREATE TABLE template " + TEMPLATE_COLUMNS);
    }
}
