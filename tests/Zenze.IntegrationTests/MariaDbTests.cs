using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using MySqlConnector;
using Xunit;
using Zenze.Migrations.MariaDb;
using Zenze.Orm;
using Zenze.Providers.MariaDb;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.MySql;
using Zenze.Scaffolding.Schema;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs on a real MariaDB server what differs from MySQL: RETURNING on insert, the upsert with VALUES() and the MariaDB column types.
/// </summary>
/// <param name="db">The MariaDB server shared by the collection</param>
[Collection("mariadb")]
public sealed class MariaDbTests(MariaDbFixture db)
{
    /// <summary>
    /// Gives the same results as the other databases for the parts of a date, the casts to portable types and the LIKE ignoring case
    /// </summary>
    [Fact]
    public async Task RunsPortableFunctions()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await using QuerySession session = new(source, MariaDbDialect.Instance);
        await PortableFunctionsScenario.RunAsync(session, "DATETIME");
    }

    /// <summary>
    /// Prepares on the server only the commands that ask for it, by the choice of the query or of the session, also in a batch.
    /// </summary>
    [Fact]
    public async Task PreparesOnlyTheCommandsThatAskForIt()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await using QuerySession session = new(source, MariaDbDialect.Instance);
        await PrepareScenario.RunAsync(session, PrepareScenario.CountMySqlPreparesAsync);
    }

    /// <summary>
    /// Writes generated entities with assigned composite keys and no database value effects
    /// </summary>
    [Fact]
    public async Task WritesWithoutDatabaseValueEffects()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await using QuerySession session = new(source, MariaDbDialect.Instance);
        Assert.True(session.CanBatch);
        await ColumnMetadataScenario.RunAsync(session, new MySqlSchemaReader(tableNames: ["effect_plain"]));
    }

    /// <summary>
    /// Checks that the migrations apply the scripts to MariaDB with the store of MySQL.
    /// </summary>
    [Fact]
    public async Task MigrationsApplyTheScripts()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS _maria_migration, mig_items");
        await MigrationScenario.RunAsync(session, options => options.UseMariaDb(), "_maria_migration", "mig_items");
    }

    /// <summary>
    /// Checks that the Ignore variants of the crudder skip the duplicate rows with INSERT IGNORE ... RETURNING; an update with the modifier is refused, as MariaDB does not tell the rows UPDATE IGNORE skips.
    /// </summary>
    [Fact]
    public async Task IgnoreVariantsSkipTheDuplicates()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS template");
        await session.ExecuteAsync("CREATE TABLE template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL UNIQUE, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
        await IgnoreScenario.RunAsync(session, IgnoreModifier.Instance, IgnoreModifier.Instance);
        await session.ExecuteAsync("DELETE FROM template");
        await OrmExtensionsScenario.RunMySqlAsync(session);
    }

    /// <summary>
    /// Reads the rows of more selects with a batch, in one round trip.
    /// </summary>
    [Fact]
    public async Task BatchReadsTheRowsOfMoreSelects()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        Assert.True(session.CanBatch);
        await session.ExecuteAsync("DROP TABLE IF EXISTS template");
        await session.ExecuteAsync("CREATE TABLE template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL UNIQUE, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
        await BatchScenario.RunAsync(session);
    }

    /// <summary>
    /// Checks that DELETE IGNORE skips the row a foreign key protects, and does not count it among the rows deleted.
    /// </summary>
    [Fact]
    public async Task DeleteIgnoreSkipsTheProtectedRows()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        await IgnoreScenario.RunForeignKeyAsync(session);
    }

    /// <summary>
    /// Checks that the crudder inserts with RETURNING and reads back the key, the defaults and the generated column, then updates and reads back the generated column; InsertManyAsync batches the inserts with RETURNING.
    /// </summary>
    [Fact]
    public async Task CrudderReadsTheInsertedRowWithReturning()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS template");
        await session.ExecuteAsync("CREATE TABLE template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();

        FixtureEntity entity = new() { Name = "abc", CreatedAt = new DateTime(2026, 1, 1) };
        Assert.Equal(1, await crudder.InsertAsync(entity));
        Assert.Equal((1, FixtureEnums.Status.Draft, 3), (entity.Id, entity.Status, entity.NameLength));
        Assert.NotEqual(default, entity.UpdatedAt);

        entity.Name = "abcd";
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        Assert.Equal(4, entity.NameLength);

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
    /// Checks that on a table of another database of the same connection, the crudder inserts with RETURNING and reads back the key, the default and the generated column there.
    /// </summary>
    [Fact]
    public async Task CrudderReturnsFromAnotherSchema()
    {
        //uso root, che può creare un altro database sullo stesso server
        await using MySqlDataSource dataSource = new(new MySqlConnectionStringBuilder(db.ConnectionString) { UserID = "root" }.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        await session.ExecuteAsync("DROP DATABASE IF EXISTS zenze_tenant_m");
        await session.ExecuteAsync("CREATE DATABASE zenze_tenant_m");
        await session.ExecuteAsync("CREATE TABLE zenze_tenant_m.template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
        FixtureCrudder crudder = new CrudderFactory(session, new TableMapFactory(session, "zenze_tenant_m")).Create<FixtureCrudder>();

        FixtureEntity entity = new() { Name = "abc", CreatedAt = new DateTime(2026, 1, 1) };
        Assert.Equal(1, await crudder.InsertAsync(entity));
        Assert.Equal((1, FixtureEnums.Status.Draft, 3), (entity.Id, entity.Status, entity.NameLength));
        Assert.Equal(1L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM zenze_tenant_m.template"));
        await session.ExecuteAsync("DROP DATABASE zenze_tenant_m");
    }

    /// <summary>
    /// Checks that the upsert updates the existing rows with VALUES(), also from a query, and keeps them when ignoring duplicates.
    /// </summary>
    [Fact]
    public async Task UpsertUsesValues()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS upsert_items");
        await session.ExecuteAsync("CREATE TABLE upsert_items (id INT PRIMARY KEY, name VARCHAR(20) NOT NULL)");
        await session.ExecuteAsync(new InsertQuery().Into("upsert_items").Values(("id", 1), ("name", "a")).NextRow().Values(("id", 2), ("name", "b")));

        await session.ExecuteAsync(new InsertQuery().Into("upsert_items").Values(("id", 1), ("name", "a2")).NextRow().Values(("id", 3), ("name", "c")).OnConflictUpdate(["id"], "name"));
        await session.ExecuteAsync(new InsertQuery().Into("upsert_items").Select(new SelectQuery().SelectRaw("id", "CONCAT(name, '!')").From("upsert_items", "u").Limit(10), "id", "name").OnConflictUpdate(["id"], "name"));
        await session.ExecuteAsync(new InsertQuery().Into("upsert_items").Values(("id", 2), ("name", "ignored")).OnConflictIgnore());

        List<string> names = await session.GetRowsAsync("SELECT name FROM upsert_items ORDER BY id", reader => reader.GetString(0));
        Assert.Equal(new[] { "a2!", "b!", "c!" }, names);
    }

    /// <summary>
    /// Checks that the schema reader maps inet6 to string and the GUID columns (uuid, char(36), binary(16)) as the GUID policy says.
    /// </summary>
    [Fact]
    public async Task SchemaReaderMapsMariaDbTypes()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS maria_types");
        await session.ExecuteAsync("CREATE TABLE maria_types (id UUID PRIMARY KEY, address INET6 NULL, code CHAR(36) NULL, token BINARY(16) NULL)");

        //leggo i GUID secondo la policy: uuid sempre con manual, tutto il convertibile con auto, niente con never
        TableSchema table = (await new MySqlSchemaReader().GetSchemaAsync(session)).Tables.Single(table => table.Name == "maria_types");
        Assert.Equal(new[] { typeof(Guid), typeof(string), typeof(string), typeof(byte[]) }, table.Columns.Select(column => column.ClrType));
        TableSchema autoTable = (await new MySqlSchemaReader(null, GuidPolicy.Auto).GetSchemaAsync(session)).Tables.Single(table => table.Name == "maria_types");
        Assert.Equal(new[] { typeof(Guid), typeof(string), typeof(Guid), typeof(Guid) }, autoTable.Columns.Select(column => column.ClrType));
        TableSchema neverTable = (await new MySqlSchemaReader(null, GuidPolicy.Never).GetSchemaAsync(session)).Tables.Single(table => table.Name == "maria_types");
        Assert.Equal(new[] { typeof(string), typeof(string), typeof(string), typeof(byte[]) }, neverTable.Columns.Select(column => column.ClrType));
    }

    /// <summary>
    /// Checks that the code generated for GUIDs stored as text (char(36) read as Guid or as string, uuid) inserts, reads by key and updates the row with the default GUID format of
    /// MySqlConnector, with GuidFormat=None and with GuidFormat=Char36; with the auto policy, binary(16) is a Guid too and needs GuidFormat=Binary16.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderWritesTextGuidsWithAnyGuidFormat()
    {
        await using (MySqlDataSource setupDataSource = new(db.ConnectionString))
        {
            await using QuerySession setupSession = new(setupDataSource, MariaDbDialect.Instance);
            await setupSession.ExecuteAsync("DROP TABLE IF EXISTS maria_guids");
            await setupSession.ExecuteAsync("CREATE TABLE maria_guids (id CHAR(36) PRIMARY KEY, hash CHAR(36) NOT NULL, token UUID NULL, raw BINARY(16) NULL)");
        }

        //genero il codice con la policy manuale (id come Guid, hash come stringa) e con la policy automatica (anche raw come Guid), e lo compilo con un esecutore
        Assembly manual = await CompileGuidCrudderAsync("Manual.Data", new MySqlSchemaReader(["maria_guids.id"]), "Hash = Guid.NewGuid().ToString(), Raw = new byte[16]");
        Assembly auto = await CompileGuidCrudderAsync("Auto.Data", new MySqlSchemaReader(null, GuidPolicy.Auto), "Hash = Guid.NewGuid(), Raw = Guid.NewGuid()");
        foreach ((Assembly assembly, string format) in new[] { (manual, ""), (manual, ";GuidFormat=None"), (manual, ";GuidFormat=Char36"), (auto, ";GuidFormat=Binary16") })
        {
            await using MySqlDataSource dataSource = new(db.ConnectionString + format);
            await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
            MethodInfo run = assembly.GetTypes().Single(type => type.Name == "Runner").GetMethod("RunAsync") ?? throw new InvalidOperationException("The runner was not compiled");
            Assert.Equal("True True True", await (Task<string>)(run.Invoke(null, [session]) ?? throw new InvalidOperationException("The runner returned nothing")));
        }
    }

    /// <summary>
    /// Generates the code of the GUID table with a schema reader and compiles it with a runner that inserts, reads by key and updates a row
    /// </summary>
    /// <param name="namespaceName">The namespace of the generated code</param>
    /// <param name="reader">The schema reader, with its GUID policy</param>
    /// <param name="values">The initializers of the values that depend on the policy</param>
    /// <returns>The compiled assembly</returns>
    private async Task<Assembly> CompileGuidCrudderAsync(string namespaceName, MySqlSchemaReader reader, string values)
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        DatabaseSchema schema = await reader.GetSchemaAsync(session);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions(namespaceName)).CreateFiles(new DatabaseSchema(schema.Name, [schema.Tables.Single(table => table.Name == "maria_guids")]));
        string runner = $$"""
            using System;
            using System.Threading.Tasks;
            using {{namespaceName}}.Crudders;
            using {{namespaceName}}.Entities;
            using Zenze.Orm;
            using Zenze.Queries.Clauses;
            using Zenze.Queries.Modifiers;
            using Zenze.Queries.Sessions;
            using Zenze.Queries.Statements;

            namespace {{namespaceName}};

            public static class Runner
            {
                public static async Task<string> RunAsync(QuerySession session)
                {
                    MariaGuidsCrudder crudder = new CrudderFactory(session).Create<MariaGuidsCrudder>();
                    Guid id = Guid.NewGuid();
                    Guid token = Guid.NewGuid();
                    MariaGuids item = new() { Id = id, Token = token, {{values}} };
                    await crudder.InsertAsync(item);
                    MariaGuids read = await crudder.SelectByPrimaryKeyAsync(id) ?? throw new InvalidOperationException("The row was not read");
                    read.Token = Guid.NewGuid();
                    int updated = await crudder.UpdateAsync(read);
                    MariaGuids again = await crudder.SelectByPrimaryKeyAsync(id) ?? throw new InvalidOperationException("The row was not read again");
                    return $"{again.Id == id && again.Hash.Equals(item.Hash)} {again.Token == read.Token && updated == 1} {Text(again.Raw) == Text(item.Raw)}";
                }

                private static string Text(object? value) => value is byte[] bytes ? Convert.ToHexString(bytes) : $"{value}";
            }
            """;
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create(namespaceName, files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(runner)), trustedAssemblies.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream assemblyStream = new();
        EmitResult emitted = compilation.Emit(assemblyStream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        return AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(assemblyStream.ToArray()));
    }

    /// <summary>
    /// Checks that hostile texts used as values, names, aliases and tags are stored and read back as they are, and the table is not dropped.
    /// </summary>
    [Fact]
    public async Task HostileTextIsDataAndNotSql()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MariaDbDialect.Instance);
        await InjectionScenario.RunAsync(session);
    }

    /// <summary>
    /// Checks that the generated code writes with the upsert by key, refuses to change a row changed by someone else after it was read, reads one row at a time, views and objects from JSON; the command tells when the code does not match the database.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderUpsertsChecksTheVersionAndStreams()
    {
        string rootConnectionString = new MySqlConnectionStringBuilder(db.ConnectionString) { UserID = "root" }.ConnectionString;
        await using (MySqlDataSource rootSource = new(rootConnectionString))
        {
            await using QuerySession root = new(rootSource, MariaDbDialect.Instance);
            await root.ExecuteAsync("CREATE DATABASE wr_scaffold");
        }
        string connectionString = new MySqlConnectionStringBuilder(rootConnectionString) { Database = "wr_scaffold" }.ConnectionString;
        await using MySqlDataSource source = new(connectionString);
        await using QuerySession session = new(source, MariaDbDialect.Instance);
        await GeneratedWritesScenario.RunAsync(session, "mariadb", connectionString, "INT AUTO_INCREMENT PRIMARY KEY", "INT AS (qty * 2) VIRTUAL", "DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6) ON UPDATE CURRENT_TIMESTAMP(6)");
        await GeneratedReadsScenario.RunAsync(session, "mariadb", connectionString, "JSON");
    }

    /// <summary>
    /// Checks that a transaction with an isolation level reads the changes of the others as that level says, the next one has the default again, and an action with a level joins only a transaction with the same level.
    /// </summary>
    [Fact]
    public async Task TransactionsUseTheIsolationLevelAsked()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await IsolationLevelScenario.RunJoinsAsync(source);
        await IsolationLevelScenario.RunReadsAsync(source, true);
    }

    /// <summary>
    /// Checks that a transaction waits for a lock as long as it asks and the wait is put back when it ends, also on the pooled connection.
    /// </summary>
    [Fact]
    public async Task TransactionWaitsForALockAsLongAsItAsks()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await LockWaitScenario.RunAsync(source, MariaDbDialect.Instance, "SELECT @@SESSION.innodb_lock_wait_timeout", "1");
    }

    /// <summary>
    /// Checks that the actions registered before the commit run inside the transaction, in order and until none is left, and a failure commits nothing.
    /// </summary>
    [Fact]
    public async Task ActionsRunBeforeTheCommit()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await BeforeCommitScenario.RunAsync(source, MariaDbDialect.Instance, "CREATE TABLE template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL UNIQUE, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
    }
}
