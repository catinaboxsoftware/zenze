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
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Hosting;
using Xunit;
using Zenze.Ado;
using Zenze.Cli;
using Zenze.Migrations;
using Zenze.Migrations.Sqlite;
using Zenze.Orm;
using Zenze.Providers.Sqlite;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;
using Zenze.Scaffolding.Sqlite;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs on a SQLite database file the crudder, the queries written by the SQLite dialect, the schema reader and the code generated from a SQLite schema.
/// Each test uses its own file in the temporary directory, deleted at the end.
/// </summary>
public sealed class SqliteTests : IDisposable
{
    /// <summary>
    /// Gives the same results as the other databases for the parts of a date, the casts to portable types and the LIKE ignoring case
    /// </summary>
    [Fact]
    public async Task RunsPortableFunctions()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(source, SqliteDialect.Instance);
        await PortableFunctionsScenario.RunAsync(session, "DATETIME");
    }

    /// <summary>
    /// Prepares on the server only the commands that ask for it, by the choice of the query or of the session, also in a batch.
    /// </summary>
    [Fact]
    public async Task PreparesOnlyTheCommandsThatAskForIt()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(source, SqliteDialect.Instance);
        await PrepareScenario.RunAsync(session);
    }

    /// <summary>
    /// Writes generated entities with assigned composite keys and no database value effects
    /// </summary>
    [Fact]
    public async Task WritesWithoutDatabaseValueEffects()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(source, SqliteDialect.Instance);
        await ColumnMetadataScenario.RunAsync(session, new SqliteSchemaReader());
    }

    /// <summary>
    /// Holds the database file of the test
    /// </summary>
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"zenze-{Guid.NewGuid():N}.db");

    /// <summary>
    /// Gets the connection string of the database file, without pooling so that the file can be deleted at the end
    /// </summary>
    private string ConnectionString => new SqliteConnectionStringBuilder { DataSource = _path, Pooling = false }.ToString();

    /// <summary>
    /// Deletes the database file
    /// </summary>
    public void Dispose()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }

    /// <summary>
    /// Checks that the crudder inserts with RETURNING, reading back the rowid key, the defaults and the generated column, updates the row and inserts more rows in a batch.
    /// </summary>
    [Fact]
    public async Task CrudderWorks()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE template (id INTEGER PRIMARY KEY, name TEXT NOT NULL, notes TEXT NULL, created_at DATETIME NOT NULL, status TEXT NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, name_length INTEGER GENERATED ALWAYS AS (length(name)) STORED)");
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();

        FixtureEntity entity = new() { Name = "abc", CreatedAt = new DateTime(2026, 1, 1) };
        Assert.Equal(1, await crudder.InsertAsync(entity));
        Assert.Equal((1, FixtureEnums.Status.Draft, 3), (entity.Id, entity.Status, entity.NameLength));
        Assert.NotEqual(default, entity.UpdatedAt);

        entity.Name = "abcd";
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        Assert.Equal(4, entity.NameLength);
        Assert.Equal(new DateTime(2026, 1, 1), (await crudder.SelectByPrimaryKeyAsync(entity.Id))?.CreatedAt);

        //inserisco più entità in un batch di INSERT ... RETURNING, con gli hook
        RecordingHook hook = new();
        crudder = new CrudderFactory(session, hooks: [hook]).Create<FixtureCrudder>();
        List<FixtureEntity> many = [.. new[] { "x", "yy" }.Select(name => new FixtureEntity { Name = name, CreatedAt = new DateTime(2026, 1, 2) })];
        Assert.Equal(2, await crudder.InsertManyAsync(many));
        Assert.Equal(new[] { 2, 3 }, many.Select(item => item.Id));
        Assert.Equal(new[] { 1, 2 }, many.Select(item => item.NameLength));
        Assert.Equal(2, hook.Changes.Count);

        //leggo le righe su oggetti con il mapping per nome, su un database vero
        await RowMappingScenario.RunAsync(session);
    }

    /// <summary>
    /// Holds a price read from a column whose values have different types, as SQLite allows.
    /// </summary>
    public sealed class PriceRow
    {
        /// <summary>
        /// Gets or sets the price
        /// </summary>
        public decimal Price { get; set; }
    }

    /// <summary>
    /// Holds a number read from a column whose first row is NULL.
    /// </summary>
    public sealed class BigNumberRow
    {
        /// <summary>
        /// Gets or sets the number
        /// </summary>
        public long Number { get; set; }
    }

    /// <summary>
    /// Checks that on a column whose first row is NULL and the next ones are large, each value is read whole and none is cut.
    /// </summary>
    [Fact]
    public async Task NullFirstRowDoesNotCutTheNextValues()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        List<BigNumberRow> rows = await session.GetRowsAsync<BigNumberRow>("SELECT NULL AS number UNION ALL SELECT 3000000000 UNION ALL SELECT 5");
        Assert.Equal(new[] { 0L, 3_000_000_000L, 5L }, rows.Select(row => row.Number));
    }

    /// <summary>
    /// Checks that on a column whose rows have different types, a whole number and then a fraction, each row is read by its own value and the fraction is not cut.
    /// </summary>
    [Fact]
    public async Task RowsOfMixedTypesAreReadByTheirOwnValue()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        List<PriceRow> rows = await session.GetRowsAsync<PriceRow>("SELECT 5 AS price UNION ALL SELECT 2.5");
        Assert.Equal(new[] { 5m, 2.5m }, rows.Select(row => row.Price));
    }

    /// <summary>
    /// Checks that the Ignore variants of the crudder skip the duplicate rows with INSERT OR IGNORE and UPDATE OR IGNORE.
    /// </summary>
    [Fact]
    public async Task IgnoreVariantsSkipTheDuplicates()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE template (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, notes TEXT NULL, created_at DATETIME NOT NULL, status TEXT NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, name_length INTEGER GENERATED ALWAYS AS (length(name)) STORED)");
        await IgnoreScenario.RunAsync(session, IgnoreModifier.Instance, null);
        await session.ExecuteAsync("DELETE FROM template");
        await SqliteOrmExtensionsScenario.RunAsync(session);
    }

    /// <summary>
    /// Reads the rows of more selects with a batch, one after the other, as the driver cannot batch.
    /// </summary>
    [Fact]
    public async Task BatchReadsTheRowsOfMoreSelects()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        Assert.False(session.CanBatch);
        await session.ExecuteAsync("CREATE TABLE template (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, notes TEXT NULL, created_at DATETIME NOT NULL, status TEXT NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, name_length INTEGER GENERATED ALWAYS AS (length(name)) STORED)");
        await BatchScenario.RunAsync(session);
    }

    /// <summary>
    /// Checks that the migrations apply the scripts to a SQLite file; registered with keys, each database gets its own history; zenze migrate applies them from the command line.
    /// </summary>
    [Fact]
    public async Task MigrationsApplyTheScripts()
    {
        await using (DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString))
        {
            await using QuerySession session = new(dataSource, SqliteDialect.Instance);
            await MigrationScenario.RunAsync(session, options => options.UseSqlite(), "_test_migration", "mig_items");
        }

        //due database registrati, uno senza chiave e uno con chiave, migrati ognuno nel suo scope
        string otherPath = _path + ".other";
        string directory = Path.Combine(Path.GetTempPath(), "zenze-host-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(Path.Combine(directory, "1_create.sql"), "CREATE TABLE host_items (id int PRIMARY KEY)");
            HostApplicationBuilder builder = Host.CreateApplicationBuilder();
            builder.Configuration["ConnectionStrings:Main"] = ConnectionString;
            builder.Configuration["ConnectionStrings:Other"] = new SqliteConnectionStringBuilder { DataSource = otherPath, Pooling = false }.ToString();
            builder.AddZenzeSqlite("Main").AddKeyedZenzeSqlite("other", "Other");
            using IHost host = builder.Build();
            IReadOnlyDictionary<string, int> applied = await host.ApplyZenzeMigrationsAsync(new MigrationOptions { Directory = directory }.UseSqlite(), [null, "other"]);
            Assert.Equal(new Dictionary<string, int> { ["default"] = 1, ["other"] = 1 }, applied);

            //lo stesso con il comando zenze migrate, che non trova niente da applicare
            MigrateArguments arguments = MigrateArguments.Parse(["migrate", "--provider", "sqlite", "--connection", ConnectionString, "--directory", directory], null);
            StringWriter report = new();
            Assert.Equal(0, await MigrateRunner.RunAsync(arguments, report));
            Assert.StartsWith("0 migration scripts applied", report.ToString());
            await Assert.ThrowsAsync<NotSupportedException>(() => MigrateRunner.RunAsync(arguments with { Schema = "other" }, new StringWriter()));
        }
        finally
        {
            if (File.Exists(otherPath)) File.Delete(otherPath);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Checks that the dialect writes LIMIT and OFFSET (also an offset alone), ON CONFLICT with excluded also after a query, UNION of a query with its own LIMIT,
    /// LIKE with ESCAPE, the string functions, the remainder and a full join as SQLite runs them.
    /// </summary>
    [Fact]
    public async Task QueriesRun()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, kind TEXT NOT NULL, name TEXT NOT NULL, qty INTEGER NOT NULL); CREATE TABLE staging (id INTEGER NOT NULL, kind TEXT NOT NULL, name TEXT NOT NULL, qty INTEGER NOT NULL)");
        await session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 1), ("kind", "a"), ("name", "x"), ("qty", 1)).NextRow().Values(("id", 2), ("kind", "a"), ("name", "y"), ("qty", 2)).NextRow().Values(("id", 3), ("kind", "b"), ("name", "z"), ("qty", 3)));
        await session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 3), ("kind", "b"), ("name", "z2"), ("qty", 4)).OnConflictUpdate(["id"], "name", "qty"));

        //aggiorno da una query, che senza la sottoquery SQLite leggerebbe come una join con ON CONFLICT come condizione
        await session.ExecuteAsync("INSERT INTO staging VALUES (2, 'a', 'y2', 5)");
        await session.ExecuteAsync(new InsertQuery().Into("items").Select(new SelectQuery().Select("id", "kind", "name", "qty").From("staging"), "id", "kind", "name", "qty").OnConflictUpdate(["id"], "name", "qty"));

        List<string> page = await session.GetRowsAsync(new SelectQuery().Select(SqlExpression.Concat("name", "kind").As("label")).From("items").OrderBy("id").Limit(2).Offset(1), reader => reader.GetString(0));
        Assert.Equal(new[] { "y2a", "z2b" }, page);
        List<long> skipped = await session.GetRowsAsync(new SelectQuery().Select("id").From("items").OrderBy("id").Offset(2), reader => reader.GetInt64(0));
        Assert.Equal(new[] { 3L }, skipped);

        //unisco una query con il proprio LIMIT, scritta come sottoquery perché SQLite non accetta la query tra parentesi
        SelectQuery lastQuery = new SelectQuery().Select("id").From("items").OrderBy("id", SortDirection.Descending).Limit(1);
        List<long> combined = await session.GetRowsAsync(new SelectQuery().Select("id").From("items").Where(new PredicateCollection().AddComparison("id", 1)).UnionAll(lastQuery), reader => reader.GetInt64(0));
        Assert.Equal(new[] { 1L, 3L }, combined);

        //cerco un testo con un carattere jolly, che con l'escape viene confrontato come testo
        await session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 4), ("kind", "c"), ("name", "50% off"), ("qty", 1)).NextRow().Values(("id", 5), ("kind", "c"), ("name", "500 off"), ("qty", 1)));
        List<string> found = await session.GetRowsAsync(new SelectQuery().Select("name").From("items").Where(new PredicateCollection().AddLike("name", $"%{LikePattern.Escape("50%", '\\')}%", '\\')), reader => reader.GetString(0));
        Assert.Equal(new[] { "50% off" }, found);

        //calcolo lunghezza, sottostringa e resto con le funzioni di SQLite, e unisco con una full join
        (long Length, string Part, long Remainder) computed = (await session.GetRowsAsync(new SelectQuery().Select(SqlExpression.Length("name"), SqlExpression.Substring("name", 1, 2), SqlExpression.Mod("qty", 3)).From("items").Where(new PredicateCollection().AddComparison("id", 4)), reader => (reader.GetInt64(0), reader.GetString(1), reader.GetInt64(2)))).Single();
        Assert.Equal((7L, "50", 1L), computed);
        long joined = await session.GetScalarAsync<long>(new SelectQuery().Select(SqlExpression.Count()).From("items", "i").FullJoin(("staging", "s"), "s.id", "i.id"));
        Assert.Equal(5L, joined);
    }

    /// <summary>
    /// Checks that the schema reader reads the rowid key (not an INT key, a DESC key nor the key of a table without rowid), the declared types, the GUID policy, the generated columns, the composite primary keys and the foreign keys (also towards the primary key without columns),
    /// not the views and the internal tables.
    /// </summary>
    [Fact]
    public async Task SchemaReaderReadsTheCatalog()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE sl_order (id INTEGER PRIMARY KEY AUTOINCREMENT, code UUID NOT NULL, amount DECIMAL(10,2) NULL, doubled DECIMAL(11,2) GENERATED ALWAYS AS (amount * 2) VIRTUAL, placed_at DATETIME NOT NULL, paid BOOLEAN NOT NULL DEFAULT 0)");
        await session.ExecuteAsync("CREATE TABLE sl_line (order_id INT NOT NULL REFERENCES sl_order, line SMALLINT NOT NULL, raw_code BLOB(16) NULL, PRIMARY KEY (order_id, line)) WITHOUT ROWID");
        await session.ExecuteAsync("CREATE TABLE sl_note (id INT NOT NULL, line SMALLINT NOT NULL, text TEXT, PRIMARY KEY (id), FOREIGN KEY (id, line) REFERENCES sl_line (order_id, line))");
        await session.ExecuteAsync("CREATE TABLE sl_desc (id INTEGER PRIMARY KEY DESC, x INT)");
        await session.ExecuteAsync("CREATE VIEW sl_order_view AS SELECT id FROM sl_order; INSERT INTO sl_order (code, placed_at) VALUES ('x', '2026-01-01')");

        DatabaseSchema schema = await new SqliteSchemaReader().GetSchemaAsync(session);

        Assert.Equal("main", schema.Name);
        Assert.Equal(new[] { "sl_desc", "sl_line", "sl_note", "sl_order" }, schema.Tables.Select(table => table.Name));
        Assert.False(schema.Tables.Single(table => table.Name == "sl_desc").Columns[0].IsAutoIncrement);
        TableSchema order = schema.Tables.Single(table => table.Name == "sl_order");
        Assert.Equal(new[] { typeof(long), typeof(Guid), typeof(decimal), typeof(decimal), typeof(DateTime), typeof(bool) }, order.Columns.Select(column => column.ClrType));
        Assert.Equal((true, false, true), (order.Columns[0].IsAutoIncrement, order.Columns[0].IsNullable, order.Columns[3].IsGenerated));
        Assert.True(order.Columns[0].IsSetOnInsert);
        Assert.True(order.Columns[3].IsSetOnInsert && order.Columns[3].IsUpdatedOnUpdate);
        Assert.True(order.Columns[5].IsSetOnInsert);
        Assert.False(order.Columns[4].IsSetOnInsert || order.Columns[5].IsGenerated || order.Columns[5].IsUpdatedOnUpdate);
        TableSchema line = schema.Tables.Single(table => table.Name == "sl_line");
        Assert.Equal(new[] { "order_id", "line" }, line.PrimaryKey);
        Assert.Equal((typeof(int), false, typeof(byte[])), (line.Columns[0].ClrType, line.Columns[0].IsAutoIncrement, line.Columns[2].ClrType));
        ForeignKeySchema toOrder = Assert.Single(line.ForeignKeys);
        Assert.Equal(("sl_order", "order_id", "id"), (toOrder.ReferencedTable, toOrder.Columns[0], toOrder.ReferencedColumns[0]));
        ForeignKeySchema toLine = Assert.Single(schema.Tables.Single(table => table.Name == "sl_note").ForeignKeys);
        Assert.Equal(new[] { "order_id", "line" }, toLine.ReferencedColumns);
        Assert.False(schema.Tables.Single(table => table.Name == "sl_note").Columns[0].IsAutoIncrement);

        //con la policy never anche UUID è testo, mentre BLOB(16) resta in byte con ogni policy, perché il driver scrive i GUID come testo
        DatabaseSchema neverSchema = await new SqliteSchemaReader(null, GuidPolicy.Never).GetSchemaAsync(session);
        ColumnSchema code = neverSchema.Tables.Single(table => table.Name == "sl_order").Columns[1];
        Assert.Equal((typeof(string), false), (code.ClrType, code.IsTextGuid));
        DatabaseSchema autoSchema = await new SqliteSchemaReader(null, GuidPolicy.Auto).GetSchemaAsync(session);
        Assert.Equal(typeof(byte[]), autoSchema.Tables.Single(table => table.Name == "sl_line").Columns[2].ClrType);
    }

    /// <summary>
    /// Checks that the scaffold command reads a SQLite database file and writes the code of its tables.
    /// </summary>
    [Fact]
    public async Task ScaffoldWritesTheCodeOfTheSchema()
    {
        await using (DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString))
        {
            await using QuerySession session = new(dataSource, SqliteDialect.Instance);
            await session.ExecuteAsync("CREATE TABLE scaffold_ticket (id INTEGER PRIMARY KEY, title TEXT NOT NULL, token UUID NOT NULL)");
        }
        string directory = Path.Combine(Path.GetTempPath(), "zenze-" + Guid.NewGuid().ToString("N"));
        try
        {
            ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "sqlite", "--connection", ConnectionString, "--output", directory, "--namespace", "Help.Data"], null);
            StringWriter report = new();
            Assert.Equal(0, await ScaffoldRunner.RunAsync(arguments, report));
            Assert.Contains("scaffold_ticket -> ScaffoldTicket", report.ToString());
            string crudder = await File.ReadAllTextAsync(Path.Combine(directory, "Crudders", "Generated", "ScaffoldTicketCrudder.g.cs"));
            Assert.Contains("row.GetGuid(", crudder);

            //in modalità query scrivo solo mappe ed enumerazioni, lascio entità e crudder della generazione precedente e li segnalo
            ScaffoldArguments queryArguments = ScaffoldArguments.Parse(["scaffold", "--provider", "sqlite", "--connection", ConnectionString, "--output", directory, "--namespace", "Help.Data", "--mode", "query"], null);
            StringWriter queryReport = new();
            Assert.Equal(0, await ScaffoldRunner.RunAsync(queryArguments, queryReport));
            Assert.Contains("scaffold_ticket -> ScaffoldTicketTableMap", queryReport.ToString());
            Assert.Contains("1 files written, 0 deleted", queryReport.ToString());
            Assert.Contains("The folders Entities and Crudders of a previous ORM generation were left as they are", queryReport.ToString());
            Assert.True(File.Exists(Path.Combine(directory, "Crudders", "Generated", "ScaffoldTicketCrudder.g.cs")));

            //un file che non esiste è un errore, non un database vuoto creato al suo posto
            ScaffoldArguments missing = ScaffoldArguments.Parse(["scaffold", "--provider", "sqlite", "--connection", $"Data Source={_path}.missing", "--output", directory, "--namespace", "Help.Data"], null);
            await Assert.ThrowsAsync<SqliteException>(() => ScaffoldRunner.RunAsync(missing, new StringWriter()));
            Assert.False(File.Exists(_path + ".missing"));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Checks that the code generated for a SQLite table with a rowid key, text, decimal, boolean, date, date and time, time, a UUID and a CHAR(36) read as GUIDs with the auto policy, and a generated column
    /// compiles, and its crudder inserts, updates and reads the row, which reads back the values as written.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderRunsOnTheDatabase()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE gen_item (id INTEGER PRIMARY KEY, name TEXT NOT NULL, price DECIMAL(10,2) NOT NULL, active BOOLEAN NOT NULL DEFAULT 1, born DATE NULL, seen_at DATETIME NULL, opens_at TIME NULL, token UUID NOT NULL, raw_token CHAR(36) NULL, name_length INTEGER GENERATED ALWAYS AS (length(name)) STORED)");

        //genero il codice e lo compilo insieme a un esecutore che lo usa con i tipi generati, e alle librerie di Zenze e del framework
        DatabaseSchema schema = await new SqliteSchemaReader(null, GuidPolicy.Auto).GetSchemaAsync(session);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Gen.Data")).CreateFiles(schema);
        string runner = """
            using System;
            using System.Threading.Tasks;
            using Gen.Data.Crudders;
            using Gen.Data.Entities;
            using Zenze.Orm;
            using Zenze.Queries.Clauses;
            using Zenze.Queries.Modifiers;
            using Zenze.Queries.Sessions;
            using Zenze.Queries.Statements;

            namespace Gen.Data;

            public static class Runner
            {
                public static async Task<string> RunAsync(QuerySession session)
                {
                    GenItemCrudder crudder = new CrudderFactory(session).Create<GenItemCrudder>();
                    Guid token = new("0f8fad5b-d9cb-469f-a165-70867728950e");
                    Guid rawToken = new("7c9e6679-7425-40de-944b-e07fc1f90ae7");
                    GenItem item = new() { Name = "abc", Price = 12.50m, Born = new DateOnly(1990, 5, 1), SeenAt = new DateTime(2026, 3, 4, 10, 20, 30), OpensAt = new TimeOnly(9, 30), Token = token, RawToken = rawToken };
                    int inserted = await crudder.InsertAsync(item);
                    string insertedText = $"{inserted} {item.Id} {item.NameLength} {item.Active}";
                    item.Price = 13.25m;
                    item.Active = false;
                    int updated = await crudder.UpdateAsync(item);
                    GenItem read = await crudder.SelectByPrimaryKeyAsync(item.Id) ?? throw new InvalidOperationException("The row was not read");
                    return FormattableString.Invariant($"{insertedText} | {updated} {read.Price} {read.Active} {read.Born:yyyy-MM-dd} {read.SeenAt:yyyy-MM-dd HH:mm:ss} {read.OpensAt:HH:mm} {read.Token == token} {read.RawToken == rawToken}");
                }
            }
            """;
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratedSqlite", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(runner)), trustedAssemblies.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream assemblyStream = new();
        EmitResult emitted = compilation.Emit(assemblyStream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        Assembly generated = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(assemblyStream.ToArray()));
        MethodInfo run = generated.GetType("Gen.Data.Runner")?.GetMethod("RunAsync") ?? throw new InvalidOperationException("The runner was not compiled");

        //inserisco, aggiorno e rileggo la riga, poi controllo che SQLite abbia salvato i GUID come testo, trovato anche da una condizione con un Guid
        Assert.Equal("1 1 3 True | 1 13.25 False 1990-05-01 2026-03-04 10:20:30 09:30 True True", await (Task<string>)(run.Invoke(null, [session]) ?? throw new InvalidOperationException("The runner returned nothing")));
        Assert.Equal(("text", "text"), (await session.GetScalarAsync<string>("SELECT typeof(token) FROM gen_item"), await session.GetScalarAsync<string>("SELECT typeof(raw_token) FROM gen_item")));
        Assert.Equal(1L, await session.GetScalarAsync<long>(new SelectQuery().Select(SqlExpression.Count()).From("gen_item").Where(new PredicateCollection().AddComparison("token", new Guid("0f8fad5b-d9cb-469f-a165-70867728950e")))));

        //confronto un decimale con un aggregato, che SQLite non converte: passato come double viene confrontato come numero
        Assert.Equal(1L, await session.GetScalarAsync<long>(new SelectQuery().Select(SqlExpression.Count()).From("gen_item").Having(new PredicateCollection().AddComparison(SqlExpression.Sum("price"), 13m, Operator.GreaterThan))));
    }

    /// <summary>
    /// Executes custom multi-table paths and their inverses with deduplicated destinations and scoped schema resolution on SQLite
    /// </summary>
    [Fact]
    public async Task CustomRelationPathsRunOnTheDatabase()
    {
        string directory = Path.Combine(Path.GetTempPath(), "zenze-relations-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
            await using QuerySession session = new(dataSource, SqliteDialect.Instance);
            await session.ExecuteAsync("CREATE TABLE rel_user (userId INTEGER PRIMARY KEY); CREATE TABLE rel_group (groupId INTEGER PRIMARY KEY); CREATE TABLE rel_profile (profileId INTEGER PRIMARY KEY, groupId INTEGER REFERENCES rel_group(groupId)); CREATE TABLE rel_link (id INTEGER PRIMARY KEY, userId INTEGER REFERENCES rel_user(userId), profileId INTEGER REFERENCES rel_profile(profileId), role TEXT NOT NULL); INSERT INTO rel_user VALUES (1), (2); INSERT INTO rel_group VALUES (100); INSERT INTO rel_profile VALUES (10,100), (20,100); INSERT INTO rel_link VALUES (1,1,10,'a'), (2,1,10,'b'), (3,1,20,'a'), (4,2,10,'a'), (5,1,NULL,'n')");
            string relationsFile = Path.Combine(directory, "customRelations.json");
            await File.WriteAllTextAsync(relationsFile, """
                [
                  [
                    {"sourceTable":"rel_user","targetTable":"rel_link","cardinality":"OneToMany","columns":[["userId","userId"]]},
                    {"sourceTable":"rel_link","targetTable":"rel_profile","cardinality":"ManyToOne","columns":[["profileId","profileId"]]}
                  ],
                  [
                    {"sourceTable":"rel_user","targetTable":"rel_link","cardinality":"OneToMany","columns":[["userId","userId"]]},
                    {"sourceTable":"rel_link","targetTable":"rel_profile","cardinality":"ManyToOne","columns":[["profileId","profileId"]]},
                    {"sourceTable":"rel_profile","targetTable":"rel_group","cardinality":"ManyToOne","columns":[["groupId","groupId"]]}
                  ],
                  [{"sourceTable":"rel_user","targetTable":"rel_link","cardinality":"OneToOne","columns":[["userId","userId"]]}]
                ]
                """);
            ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "sqlite", "--connection", ConnectionString, "--output", directory, "--namespace", "RelationSqlite.Data", "--custom-relations", relationsFile, "--schema-alias", "main=logical"], null);
            Assert.Equal(0, await ScaffoldRunner.RunAsync(arguments, new StringWriter()));
            string runner = """
                using System.Threading.Tasks;
                using System;
                using RelationSqlite.Data.Crudders;
                using RelationSqlite.Data.Entities;
                using RelationSqlite.Data.TableMaps;
                using Zenze.Orm;
                using Zenze.Queries.Clauses;
                using Zenze.Queries.Modifiers;
                using Zenze.Queries.Sessions;
                using Zenze.Queries.Statements;
                using Zenze.Queries.Mapping;

                namespace RelationSqlite.Data;

                /// <summary>
                /// Exercises generated relation paths against the supplied SQLite session
                /// </summary>
                public static class Runner
                {
                    /// <summary>
                    /// Reads both directions and preserves association rows independently of destination deduplication
                    /// </summary>
                    /// <param name="session">The database session</param>
                    /// <returns>The observed result counts</returns>
                    public static async Task<string> RunAsync(QuerySession session)
                    {
                        CrudderFactory factory = new(session, new TableMapFactory(session, null, context => context.SchemaReference == "logical" ? "main" : context.SchemaReference));
                        RelUserCrudder users = factory.Create<RelUserCrudder>();
                        RelProfileCrudder profiles = factory.Create<RelProfileCrudder>();
                        var selectedProfiles = await users.GetRelatedRelProfileListByUserIdAsync(new RelUser { UserId = 1 });
                        var selectedUsers = await profiles.GetRelatedRelUserListByProfileIdAsync(new RelProfile { ProfileId = 10 });
                        var associations = await users.GetRelatedRelLinkListByUserIdAsync(new RelUser { UserId = 1 });
                        var missing = await users.GetRelatedRelProfileListByUserIdAsync(new RelUser { UserId = 999 });
                        var selectedGroups = await users.GetRelatedRelGroupListByUserIdAsync(new RelUser { UserId = 1 });
                        var groupUsers = await factory.Create<RelGroupCrudder>().GetRelatedRelUserListByGroupIdAsync(new RelGroup { GroupId = 100 });
                        bool rejected = false;
                        try
                        {
                            await users.GetRelatedRelLinkByUserIdAsync(new RelUser { UserId = 1 });
                        }
                        catch (InvalidOperationException)
                        {
                            rejected = true;
                        }
                        return $"{selectedProfiles.Count},{selectedUsers.Count},{associations.Count},{missing.Count},{selectedGroups.Count},{groupUsers.Count},{rejected}";
                    }
                }
                """;
            //compilo il risultato dello scaffold ed eseguo le query sul database reale, includendo duplicati e valori null nel ponte
            string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
            var trees = Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories).Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path))).Append(CSharpSyntaxTree.ParseText(runner));
            CSharpCompilation compilation = CSharpCompilation.Create("GeneratedRelationSqlite", trees, trustedAssemblies.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            using MemoryStream stream = new();
            EmitResult result = compilation.Emit(stream);
            Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
            Assembly generated = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(stream.ToArray()));
            MethodInfo method = generated.GetType("RelationSqlite.Data.Runner")?.GetMethod("RunAsync") ?? throw new InvalidOperationException();
            Assert.Equal("2,2,4,0,1,2,True", await (method.Invoke(null, [session]) as Task<string> ?? throw new InvalidOperationException()));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Checks that hostile texts used as values, names, aliases and tags are stored and read back as they are, and the table is not dropped.
    /// </summary>
    [Fact]
    public async Task HostileTextIsDataAndNotSql()
    {
        await using DbDataSource dataSource = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(dataSource, SqliteDialect.Instance);
        await InjectionScenario.RunAsync(session);
    }

    /// <summary>
    /// Checks that a column of a type without a .NET one stops the scaffold with an error that says how to leave it out, and the column or its table can be left out.
    /// </summary>
    [Fact]
    public async Task LeavesOutColumnsOfUnsupportedTypes()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(source, SqliteDialect.Instance);
        await ExclusionScenario.RunAsync(session, "sqlite", ConnectionString, "");
    }

    /// <summary>
    /// Checks that the generated code writes with the upsert by key, refuses to change a row changed by someone else after it was read, reads one row at a time, views and objects from JSON; the command tells when the code does not match the database.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderUpsertsChecksTheVersionAndStreams()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await using QuerySession session = new(source, SqliteDialect.Instance);
        await GeneratedWritesScenario.RunAsync(session, "sqlite", ConnectionString, "INTEGER PRIMARY KEY", "INT GENERATED ALWAYS AS (qty * 2) STORED");
        await GeneratedReadsScenario.RunAsync(session, "sqlite", ConnectionString, "JSON");
    }

    /// <summary>
    /// Checks that when the commit itself fails the entity goes back as it was, so the same update can be repeated once the cause is gone.
    /// </summary>
    [Fact]
    public async Task AFailedCommitPutsTheEntityBack()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString + ";Foreign Keys=True");
        await using QuerySession session = new(source, SqliteDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE parents (id INTEGER PRIMARY KEY); CREATE TABLE template (id INTEGER PRIMARY KEY, name TEXT NOT NULL, notes TEXT NULL REFERENCES parents (id) DEFERRABLE INITIALLY DEFERRED, created_at DATETIME NOT NULL, status TEXT NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, name_length INTEGER GENERATED ALWAYS AS (length(name)) STORED)");
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        FixtureEntity entity = new() { Name = "a", CreatedAt = new DateTime(2026, 1, 1) };
        await crudder.InsertAsync(entity);
        entity.Notes = "7";
        await Assert.ThrowsAnyAsync<DbException>(() => crudder.UpdateManyAsync([entity]));
        Assert.True(entity.IsColumnChanged(crudder.Table.Notes));
        await session.ExecuteAsync("INSERT INTO parents VALUES (7)");
        Assert.Equal(1, await crudder.UpdateManyAsync([entity]));
    }

    /// <summary>
    /// Checks that SQLite runs every transaction as serializable and the driver refuses a level it does not know, leaving the session without a transaction; an action with a level joins only a transaction opened with the same level.
    /// </summary>
    [Fact]
    public async Task TransactionsUseTheIsolationLevelAsked()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await IsolationLevelScenario.RunJoinsAsync(source);

        await using DbSession session = new(source);
        await session.BeginTransactionAsync(new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted });
        Assert.Equal(IsolationLevel.Serializable, session.CurrentTransaction?.IsolationLevel);
        await session.RollbackTransactionAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => session.BeginTransactionAsync(new TransactionOptions { IsolationLevel = IsolationLevel.Snapshot }));
        Assert.False(session.InTransaction);
        await session.BeginTransactionAsync();
        await session.RollbackTransactionAsync();
    }

    /// <summary>
    /// Checks that SQLite has no wait for a lock to set and refuses it, before beginning the transaction.
    /// </summary>
    [Fact]
    public async Task WaitForALockIsRefused()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await LockWaitScenario.RunRefusedAsync(source, SqliteDialect.Instance);
    }

    /// <summary>
    /// Checks that the actions registered before the commit run inside the transaction, in order and until none is left, and a failure commits nothing.
    /// </summary>
    [Fact]
    public async Task ActionsRunBeforeTheCommit()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString);
        await BeforeCommitScenario.RunAsync(source, SqliteDialect.Instance, "CREATE TABLE template (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE, notes TEXT NULL, created_at DATETIME NOT NULL, status TEXT NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP, name_length INTEGER GENERATED ALWAYS AS (length(name)) STORED)");
    }

    /// <summary>
    /// Checks that a commit that the database refuses drops the actions after the rollback, as every failed commit whose result the session cannot know, and leaves nothing committed.
    /// </summary>
    [Fact]
    public async Task AFailedCommitDropsTheActionsAfterTheRollback()
    {
        await using DbDataSource source = SqliteFactory.Instance.CreateDataSource(ConnectionString + ";Foreign Keys=True");
        await using QuerySession session = new(source, SqliteDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE parents (id INTEGER PRIMARY KEY); CREATE TABLE children (id INTEGER PRIMARY KEY, parent_id INTEGER NOT NULL REFERENCES parents (id) DEFERRABLE INITIALLY DEFERRED)");
        bool isRun = false;
        await Assert.ThrowsAnyAsync<DbException>(() => session.RunInTransactionAsync(async ct =>
        {
            await session.ExecuteAsync("INSERT INTO children VALUES (1, 7)", cancellationToken: ct);
            await session.AfterRollbackAsync(_ =>
            {
                isRun = true;
                return Task.CompletedTask;
            }, ct);
        }));
        Assert.False(isRun);
        Assert.False(session.InTransaction);
        Assert.Equal(0L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM children"));
    }
}
