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
using Npgsql;
using Xunit;
using Zenze.Ado;
using Zenze.Cli;
using Zenze.Migrations;
using Zenze.Migrations.PostgreSql;
using Zenze.Orm;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Expressions;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.PostgreSql;
using Zenze.Scaffolding.Schema;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs on a real PostgreSQL server the crudder, the queries written by the PostgreSQL dialect and the schema reader.
/// </summary>
/// <param name="db">The PostgreSQL server shared by the collection</param>
[Collection("postgresql")]
public sealed class PostgreSqlTests(PostgreSqlFixture db)
{
    /// <summary>
    /// Gives the same results as the other databases for the parts of a date, the casts to portable types and the LIKE ignoring case
    /// </summary>
    [Fact]
    public async Task RunsPortableFunctions()
    {
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(source, PostgreSqlDialect.Instance);
        await PortableFunctionsScenario.RunAsync(session, "timestamp");
    }

    /// <summary>
    /// Prepares on the server only the commands that ask for it, by the choice of the query or of the session, also in a batch.
    /// </summary>
    [Fact]
    public async Task PreparesOnlyTheCommandsThatAskForIt()
    {
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(source, PostgreSqlDialect.Instance);
        await PrepareScenario.RunAsync(session);
    }

    /// <summary>
    /// Gives a parameter the type, the size, the precision and the scale of its value, in a command and in a batch, and leaves the other parameters to the driver
    /// </summary>
    [Fact]
    public async Task GivesTheParametersTheirType()
    {
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(source, PostgreSqlDialect.Instance);
        Dictionary<string, object?> parameters = new() { ["@typed"] = new DbParameterValue(7, DbType.Int64), ["@amount"] = new DbParameterValue(1.5m, DbType.Decimal) { Precision = 29, Scale = 2 }, ["@text"] = new DbParameterValue("abc", DbType.String) { Size = 2 }, ["@missing"] = new DbParameterValue(null, DbType.Int32), ["@plain"] = 7 };
        const string TYPES_SQL = "SELECT pg_typeof(@typed)::text || ' ' || @text || ' ' || pg_typeof(@missing)::text || ' ' || pg_typeof(@plain)::text";
        await using (DbCommand command = await session.GetCommandAsync(TYPES_SQL + " || ' ' || @amount::text", new CommandOptions { Parameters = parameters }))
        {
            DbParameter amount = command.Parameters["@amount"];
            Assert.Equal((DbType.Decimal, (byte)29, (byte)2), (amount.DbType, amount.Precision, amount.Scale));
            Assert.Equal("bigint ab integer integer 1.5", await command.ExecuteScalarAsync());
        }
        await using DbBatchReader batch = await session.GetBatchReaderAsync([(TYPES_SQL, parameters.Where(parameter => parameter.Key != "@amount").ToDictionary())]);
        Assert.True(await batch.Reader.ReadAsync());
        Assert.Equal("bigint ab integer integer", batch.Reader.GetString(0));
    }

    /// <summary>
    /// Writes generated entities with assigned composite keys and no database value effects
    /// </summary>
    [Fact]
    public async Task WritesWithoutDatabaseValueEffects()
    {
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(source, PostgreSqlDialect.Instance);
        Assert.True(session.CanBatch);
        await ColumnMetadataScenario.RunAsync(session, new PostgreSqlSchemaReader(tableNames: ["effect_plain"]));
    }

    /// <summary>
    /// Checks that the migrations apply the scripts to PostgreSQL, also in another schema through the search path, and wait for the advisory lock held by another instance;
    /// a failing script is undone.
    /// </summary>
    [Fact]
    public async Task MigrationsApplyTheScripts()
    {
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using (QuerySession session = new(dataSource, PostgreSqlDialect.Instance))
        {
            await session.ExecuteAsync("DROP TABLE IF EXISTS _pg_migration, mig_items");
            await MigrationScenario.RunAsync(session, options => options.UsePostgreSql(), "_pg_migration", "mig_items");
        }

        //gli script girano nello schema dato, dove viene creata anche la storia
        await using (QuerySession schemaSession = new(dataSource, PostgreSqlDialect.Instance))
        {
            await schemaSession.ExecuteAsync("DROP SCHEMA IF EXISTS zenze_migrations CASCADE; CREATE SCHEMA zenze_migrations");
            await MigrationScenario.RunAsync(schemaSession, options => options.UsePostgreSql(), "_schema_migration", "mig_schema_items", "zenze_migrations");
            Assert.Equal(4L, await schemaSession.GetScalarAsync<long>("SELECT COUNT(*) FROM zenze_migrations._schema_migration"));
        }

        //con il lock tenuto da un'altra sessione la migrazione aspetta fino al tempo massimo e si ferma senza eseguire script
        await using QuerySession holder = new(dataSource, PostgreSqlDialect.Instance);
        await using QuerySession waiting = new(dataSource, PostgreSqlDialect.Instance);
        Assert.True(await holder.GetScalarAsync<bool>("SELECT pg_try_advisory_lock(hashtext('held_migration'))"));
        MigrationRunner runner = new(new MigrationOptions { Directory = Path.GetTempPath(), TableName = "_lock_migration", LockName = "held_migration", LockTimeout = TimeSpan.FromSeconds(1) }.UsePostgreSql());
        await Assert.ThrowsAsync<MigrationException>(() => runner.ApplyAsync(new MigrationTarget("test", waiting)));
    }

    /// <summary>
    /// Checks that the Ignore variants of the crudder skip the duplicate rows with ON CONFLICT DO NOTHING; PostgreSQL has no modifier for UPDATE.
    /// </summary>
    [Fact]
    public async Task IgnoreVariantsSkipTheDuplicates()
    {
        await using (NpgsqlDataSource setupDataSource = NpgsqlDataSource.Create(db.ConnectionString))
        {
            await using QuerySession setupSession = new(setupDataSource, PostgreSqlDialect.Instance);
            await setupSession.ExecuteAsync("DROP TABLE IF EXISTS template; DROP TYPE IF EXISTS template_status; CREATE TYPE template_status AS ENUM ('draft', 'published')");
        }
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE template (id integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, name varchar(50) NOT NULL UNIQUE, notes varchar(200) NULL, created_at timestamp NOT NULL, status template_status NOT NULL DEFAULT 'draft', updated_at timestamp NOT NULL DEFAULT now(), name_length integer GENERATED ALWAYS AS (char_length(name)) STORED)");
        await IgnoreScenario.RunAsync(session, null, null);
        await session.ExecuteAsync("DELETE FROM template");
        await OrmExtensionsScenario.RunPostgreSqlAsync(session);
    }

    /// <summary>
    /// Checks that the crudder inserts with RETURNING, reading back the identity key, the enumeration default, the timestamp default and the generated column,
    /// then updates an enumeration column and reads back the generated column.
    /// </summary>
    [Fact]
    public async Task CrudderWorks()
    {
        //creo il tipo enum con un'altra connessione, perché Npgsql legge i tipi del database alla prima connessione di una data source
        await using (NpgsqlDataSource setupDataSource = NpgsqlDataSource.Create(db.ConnectionString))
        {
            await using QuerySession setupSession = new(setupDataSource, PostgreSqlDialect.Instance);
            await setupSession.ExecuteAsync("DROP TABLE IF EXISTS template; DROP TYPE IF EXISTS template_status; CREATE TYPE template_status AS ENUM ('draft', 'published')");
        }
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        await session.ExecuteAsync("CREATE TABLE template (id integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, name varchar(50) NOT NULL, notes varchar(200) NULL, created_at timestamp NOT NULL, status template_status NOT NULL DEFAULT 'draft', updated_at timestamp NOT NULL DEFAULT now(), name_length integer GENERATED ALWAYS AS (char_length(name)) STORED)");
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();

        FixtureEntity entity = new() { Name = "abc", CreatedAt = new DateTime(2026, 1, 1) };
        Assert.Equal(1, await crudder.InsertAsync(entity));
        Assert.Equal((1, FixtureEnums.Status.Draft, 3), (entity.Id, entity.Status, entity.NameLength));
        Assert.NotEqual(default, entity.UpdatedAt);

        entity.Name = "abcd";
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        Assert.Equal(4, entity.NameLength);

        //scrivo una colonna enum con il cast che il codice generato usa per PostgreSQL, perché un parametro text non viene convertito
        await session.ExecuteAsync(new UpdateQuery().Update(crudder.Table).Set(crudder.Table.Status, SqlExpression.Cast(SqlExpression.Value("published"), "template_status")).Where(new PredicateCollection().AddComparison(crudder.Table.Id, entity.Id)));
        Assert.Equal(FixtureEnums.Status.Published, (await crudder.SelectByPrimaryKeyAsync(entity.Id))?.Status);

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
    /// Checks that the dialect writes LIMIT and OFFSET, ON CONFLICT with EXCLUDED, FOR SHARE with NOWAIT, GROUPING SETS with GROUPING() and the string functions as PostgreSQL runs them.
    /// </summary>
    [Fact]
    public async Task QueriesRun()
    {
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS items; CREATE TABLE items (id integer PRIMARY KEY, kind varchar(10) NOT NULL, name varchar(20) NOT NULL, qty integer NOT NULL)");
        await session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 1), ("kind", "a"), ("name", "x"), ("qty", 1)).NextRow().Values(("id", 2), ("kind", "a"), ("name", "y"), ("qty", 2)).NextRow().Values(("id", 3), ("kind", "b"), ("name", "z"), ("qty", 3)));
        await session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 3), ("kind", "b"), ("name", "z2"), ("qty", 4)).OnConflictUpdate(["id"], "name", "qty"));

        List<string> page = await session.GetRowsAsync(new SelectQuery().Select(SqlExpression.Concat("name", "kind").As("label")).From("items").OrderBy("id").Limit(2).Offset(1), reader => reader.GetString(0));
        Assert.Equal(new[] { "ya", "z2b" }, page);

        //cerco un testo con un carattere jolly, che con l'escape viene confrontato come testo
        await session.ExecuteAsync(new InsertQuery().Into("items").Values(("id", 4), ("kind", "c"), ("name", "50% off"), ("qty", 1)).NextRow().Values(("id", 5), ("kind", "c"), ("name", "500 off"), ("qty", 1)));
        List<string> found = await session.GetRowsAsync(new SelectQuery().Select("name").From("items").Where(new PredicateCollection().AddLike("name", $"%{LikePattern.Escape("50%", '\\')}%", '\\')), reader => reader.GetString(0));
        Assert.Equal(new[] { "50% off" }, found);
        await session.ExecuteAsync("DELETE FROM items WHERE id > 3");

        SelectQuery totalsQuery = new SelectQuery().Select("kind").Select(SqlExpression.Sum("qty").As("total")).Select(SqlExpression.Grouping("kind").As("is_total")).From("items").GroupingSets(["kind"], []).OrderBy("is_total").OrderBy("kind");
        List<(string? Kind, long Total)> totals = await session.GetRowsAsync(totalsQuery, reader => (reader.IsDBNull(0) ? null : reader.GetString(0), reader.GetInt64(1)));
        Assert.Equal(new (string?, long)[] { ("a", 3), ("b", 4), (null, 7) }, totals);

        await session.RunInTransactionAsync(async ct => Assert.Equal(3, (await session.GetRowsAsync(new SelectQuery().Select("id").From("items").ForShare(LockWait.NoWait), reader => reader.GetInt32(0), ct)).Count));
    }

    /// <summary>
    /// Checks that the schema reader reads identity and serial keys, generated and enumeration columns with their type, arrays, uuid, comments, composite primary keys and foreign keys, keys with INCLUDE columns and nested domains, not the views.
    /// </summary>
    [Fact]
    public async Task SchemaReaderReadsTheCatalog()
    {
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        await session.ExecuteAsync("DROP VIEW IF EXISTS pg_order_view; DROP TABLE IF EXISTS pg_line; DROP TABLE IF EXISTS pg_order; DROP TYPE IF EXISTS pg_order_status; CREATE TYPE pg_order_status AS ENUM ('new', 'paid')");
        await session.ExecuteAsync("CREATE TABLE pg_order (id serial PRIMARY KEY, code uuid NOT NULL, status pg_order_status NOT NULL, tags text[] NULL, amount numeric(10,2) NULL, doubled numeric(11,2) GENERATED ALWAYS AS (amount * 2) STORED, placed_at timestamptz NOT NULL)");
        await session.ExecuteAsync("COMMENT ON TABLE pg_order IS 'Ordini'; COMMENT ON COLUMN pg_order.code IS 'Codice pubblico'");
        await session.ExecuteAsync("CREATE TABLE pg_line (order_id integer NOT NULL REFERENCES pg_order (id), line smallint NOT NULL, id bigint GENERATED ALWAYS AS IDENTITY, PRIMARY KEY (order_id, line))");
        await session.ExecuteAsync("CREATE VIEW pg_order_view AS SELECT id FROM pg_order");
        await session.ExecuteAsync("DROP TABLE IF EXISTS pg_include; DROP DOMAIN IF EXISTS pg_outer; DROP DOMAIN IF EXISTS pg_inner; CREATE DOMAIN pg_inner AS jsonb DEFAULT '{}'::jsonb; CREATE DOMAIN pg_outer AS pg_inner; CREATE TABLE pg_include (a integer, b integer, j pg_outer NOT NULL, PRIMARY KEY (a) INCLUDE (b))");

        await session.ExecuteAsync("CREATE SCHEMA catalog_shared; CREATE TABLE catalog_shared.external_key (id integer PRIMARY KEY); CREATE TABLE pg_external (id integer PRIMARY KEY, external_id integer REFERENCES catalog_shared.external_key(id))");

        DatabaseSchema schema = await new PostgreSqlSchemaReader().GetSchemaAsync(session);

        Assert.Equal("catalog_shared", Assert.Single(schema.Tables.Single(table => table.Name == "pg_external").ForeignKeys).ReferencedSchema);
        DatabaseSchema selected = await new PostgreSqlSchemaReader(schemaName: "catalog_shared", tableNames: ["external_key"]).GetSchemaAsync(session);
        Assert.Equal("external_key", Assert.Single(selected.Tables).Name);
        Assert.Equal("public", schema.Name);
        Assert.DoesNotContain(schema.Tables, table => table.Name == "pg_order_view");
        TableSchema order = schema.Tables.Single(table => table.Name == "pg_order");
        Assert.Equal("Ordini", order.Comment);
        Assert.Equal(new[] { typeof(int), typeof(Guid), typeof(string), typeof(string[]), typeof(decimal), typeof(decimal), typeof(DateTime) }, order.Columns.Select(column => column.ClrType));
        Assert.Equal((true, "Codice pubblico", true), (order.Columns[0].IsAutoIncrement, order.Columns[1].Comment, order.Columns[5].IsGenerated));
        Assert.Equal(new[] { "new", "paid" }, order.Columns[2].EnumValues);
        Assert.Equal("pg_order_status", order.Columns[2].DbTypeName);
        TableSchema line = schema.Tables.Single(table => table.Name == "pg_line");
        Assert.Equal(new[] { "order_id", "line" }, line.PrimaryKey);
        Assert.True(line.Columns[2].IsAutoIncrement);
        ForeignKeySchema foreignKey = Assert.Single(line.ForeignKeys);
        Assert.Equal(("pg_order", "order_id", "id"), (foreignKey.ReferencedTable, foreignKey.Columns[0], foreignKey.ReferencedColumns[0]));
        TableSchema include = schema.Tables.Single(table => table.Name == "pg_include");
        Assert.Equal(new[] { "a" }, include.PrimaryKey);
        Assert.Equal((typeof(string), "pg_outer"), (include.Columns[2].ClrType, include.Columns[2].DbTypeName));
        Assert.True(include.Columns[2].IsSetOnInsert);
        Assert.False(include.Columns[2].IsNullable);
    }

    /// <summary>
    /// Reads a shared enum name and schema independently of the search path and writes its values after the search path changes
    /// </summary>
    [Fact]
    public async Task PreservesSharedTypeSchemasOutsideTheRuntimeSearchPath()
    {
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        await session.ExecuteAsync("CREATE SCHEMA \"shared.types\"; CREATE TYPE \"shared.types\".\"State\" AS ENUM ('ready', 'done'); CREATE TABLE public.pg_shared_item (state \"shared.types\".\"State\", states \"shared.types\".\"State\"[], data jsonb, id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY)");
        try
        {
            await session.ExecuteAsync("SET search_path TO public, \"shared.types\"");
            DatabaseSchema schema = await new PostgreSqlSchemaReader().GetSchemaAsync(session);
            TableSchema item = schema.Tables.Single(table => table.Name == "pg_shared_item");
            Assert.Equal(("\"State\"", "shared.types"), (item.Columns[0].DbTypeName, item.Columns[0].DbTypeOwnerSchema));
            Assert.Equal(("\"State\"[]", "shared.types"), (item.Columns[1].DbTypeName, item.Columns[1].DbTypeOwnerSchema));
            Assert.Equal(("jsonb", "pg_catalog"), (item.Columns[2].DbTypeName, item.Columns[2].DbTypeOwnerSchema));
            await session.ExecuteAsync("SET search_path TO public");
            var files = new CodeGenerator(new ScaffoldingOptions("SharedTypes.Data", Mode: ScaffoldMode.Query)).CreateFiles(new DatabaseSchema(schema.Name, [item]));
            const string RUNNER = """
                using System.Threading.Tasks;
                using SharedTypes.Data.Enums;
                using SharedTypes.Data.TableMaps;
                using Zenze.Queries.Clauses;
                using Zenze.Queries.Modifiers;
                using Zenze.Queries.Sessions;
                using Zenze.Queries.Statements;

                public static class SharedTypeWriter
                {
                    public static Task<int> InsertAsync(QuerySession session)
                    {
                        PgSharedItemTableMap table = new();
                        return session.ExecuteAsync(new InsertQuery().Into(table).Value(table.State, PgSharedItemEnums.State.Ready));
                    }
                }
                """;
            string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
            CSharpCompilation compilation = CSharpCompilation.Create("SharedTypeModels", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(RUNNER)), assemblies.Append(typeof(ICrudder<>).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            using MemoryStream stream = new();
            EmitResult emitted = compilation.Emit(stream);
            Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
            MethodInfo method = Assembly.Load(stream.ToArray()).GetType("SharedTypeWriter")?.GetMethod("InsertAsync") ?? throw new InvalidOperationException();
            Assert.Equal(1, await (method.Invoke(null, [session]) as Task<int> ?? throw new InvalidOperationException()));
            Assert.Equal("ready", await session.GetScalarAsync<string>("SELECT state::text FROM public.pg_shared_item"));
        }
        finally
        {
            await session.ExecuteAsync("DROP TABLE public.pg_shared_item; DROP SCHEMA \"shared.types\" CASCADE");
        }
    }

    /// <summary>
    /// Applies qualified GUID overrides to the exact physical schema while importing a case-distinct referenced table
    /// </summary>
    [Fact]
    public async Task QualifiedGuidOverridesRespectSchemaCase()
    {
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        string directory = Path.Combine(Path.GetTempPath(), "zenze-guid-case-" + Guid.NewGuid().ToString("N"));
        await session.ExecuteAsync("CREATE SCHEMA guid_case; CREATE SCHEMA \"Guid_Case\"; CREATE TABLE guid_case.profile (id integer PRIMARY KEY); CREATE TABLE \"Guid_Case\".profile (id uuid PRIMARY KEY); CREATE TABLE guid_case.membership (id integer PRIMARY KEY, profile_id uuid REFERENCES \"Guid_Case\".profile(id))");
        try
        {
            NpgsqlConnectionStringBuilder connection = new(db.ConnectionString) { SearchPath = "guid_case" };
            ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "postgresql", "--connection", connection.ConnectionString, "--output", directory, "--namespace", "GuidCase.Data", "--guid", "Guid_Case.profile.id", "--entity-name", "Guid_Case.profile=SharedProfile"], null);
            Assert.Equal(0, await ScaffoldRunner.RunAsync(arguments, new StringWriter()));
            Assert.Contains("public int Id", await File.ReadAllTextAsync(Path.Combine(directory, "Entities", "Generated", "Profile.g.cs")));
            Assert.Contains("public Guid Id", await File.ReadAllTextAsync(Path.Combine(directory, "Entities", "Generated", "SharedProfile.g.cs")));
            await Assert.ThrowsAsync<InvalidOperationException>(() => ScaffoldRunner.RunAsync(arguments with { GuidColumns = ["GUID_CASE.profile.id"] }, new StringWriter()));
            await Assert.ThrowsAsync<NotSupportedException>(() => ScaffoldRunner.RunAsync(arguments with { GuidColumns = ["Guid_Case.profile.id", "guid_case.profile.id"] }, new StringWriter()));
        }
        finally
        {
            await session.ExecuteAsync("DROP SCHEMA guid_case CASCADE; DROP SCHEMA \"Guid_Case\" CASCADE");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Checks that the scaffold command reads a PostgreSQL schema and writes crudders that cast the values of enumeration columns to their type.
    /// </summary>
    [Fact]
    public async Task ScaffoldWritesTheCodeOfTheSchema()
    {
        await using (NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString))
        {
            await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
            await session.ExecuteAsync("DROP TABLE IF EXISTS scaffold_ticket; DROP TYPE IF EXISTS scaffold_state; CREATE TYPE scaffold_state AS ENUM ('open', 'closed'); CREATE TABLE scaffold_ticket (id serial PRIMARY KEY, state scaffold_state NOT NULL)");
        }
        string directory = Path.Combine(Path.GetTempPath(), "zenze-" + Guid.NewGuid().ToString("N"));
        try
        {
            ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "postgresql", "--connection", db.ConnectionString, "--output", directory, "--namespace", "Help.Data"], null);
            Assert.Equal(0, await ScaffoldRunner.RunAsync(arguments, new StringWriter()));
            Assert.Contains("useDbValue ? Table.State.GetDbValue(entity.State) : entity.State", await File.ReadAllTextAsync(Path.Combine(directory, "Crudders", "Generated", "ScaffoldTicketCrudder.g.cs")));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Checks that the code generated for a PostgreSQL table with enumerations (also quoted and in arrays), jsonb, a domain, inet, time, uuid, an identity key and a generated column
    /// compiles, and its crudder inserts, updates and reads the row on the server, casting the values the server does not convert from text.
    /// The same code works on the same table of another schema, outside the search path, whose enumeration has the same name: the casts follow the schema of the map.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderRunsOnTheServer()
    {
        //creo i tipi e le tabelle, anche nell'altro schema, con un'altra data source, perché Npgsql legge i tipi alla prima connessione
        await using (NpgsqlDataSource setupDataSource = NpgsqlDataSource.Create(db.ConnectionString))
        {
            await using QuerySession setupSession = new(setupDataSource, PostgreSqlDialect.Instance);
            await setupSession.ExecuteAsync("DROP SCHEMA IF EXISTS gen_tenant CASCADE; DROP TABLE IF EXISTS gen_item; DROP TYPE IF EXISTS \"Mood\"; DROP DOMAIN IF EXISTS gen_code; CREATE TYPE \"Mood\" AS ENUM ('happy', 'sad'); CREATE DOMAIN gen_code AS varchar(10)");
            await setupSession.ExecuteAsync("CREATE TABLE gen_item (id integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, name text NOT NULL, data jsonb NULL, mood \"Mood\" NOT NULL, moods \"Mood\"[] NULL, code gen_code NULL, address inet NULL, opens_at time NULL, token uuid NOT NULL DEFAULT gen_random_uuid(), name_length integer GENERATED ALWAYS AS (char_length(name)) STORED)");
            await setupSession.ExecuteAsync("CREATE SCHEMA gen_tenant; CREATE TYPE gen_tenant.\"Mood\" AS ENUM ('happy', 'sad'); CREATE DOMAIN gen_tenant.gen_code AS varchar(10)");
            await setupSession.ExecuteAsync("CREATE TABLE gen_tenant.gen_item (id integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, name text NOT NULL, data jsonb NULL, mood gen_tenant.\"Mood\" NOT NULL, moods gen_tenant.\"Mood\"[] NULL, code gen_tenant.gen_code NULL, address inet NULL, opens_at time NULL, token uuid NOT NULL DEFAULT gen_random_uuid(), name_length integer GENERATED ALWAYS AS (char_length(name)) STORED)");
        }
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);

        //genero il codice della sola tabella e lo compilo insieme a un esecutore che lo usa con i tipi generati, e alle librerie di Zenze e del framework
        DatabaseSchema schema = await new PostgreSqlSchemaReader().GetSchemaAsync(session);
        DatabaseSchema itemSchema = new(schema.Name, [schema.Tables.Single(table => table.Name == "gen_item")]);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Gen.Data")).CreateFiles(itemSchema);
        string runner = """
            using System;
            using System.Net;
            using System.Threading.Tasks;
            using Gen.Data.Crudders;
            using Gen.Data.Entities;
            using Gen.Data.Enums;
            using Zenze.Orm;
            using Zenze.Orm.PostgreSql;
            using Zenze.Queries.Clauses;
            using Zenze.Queries.Modifiers;
            using Zenze.Queries.Sessions;
            using Zenze.Queries.Statements;
            using Zenze.Queries.Mapping;
            using Zenze.Queries.Predicates;

            namespace Gen.Data;

            public static class Runner
            {
                public static async Task<string> RunAsync(QuerySession session, string? schema)
                {
                    GenItemCrudder crudder = new CrudderFactory(session, new TableMapFactory(session, schema)).Create<GenItemCrudder>();
                    GenItem item = new() { Name = "abc", Data = "{\"a\": 1}", Mood = GenItemEnums.Mood.Happy, Moods = ["happy", "sad"], Code = "X1", Address = IPAddress.Parse("10.0.0.1"), OpensAt = new TimeOnly(9, 30) };
                    int inserted = await crudder.InsertAsync(item);
                    string insertedText = $"{inserted} {item.Id} {item.NameLength} {item.Token != Guid.Empty}";
                    item.Mood = GenItemEnums.Mood.Sad;
                    item.Data = "{\"a\": 2}";
                    int updated = await crudder.UpdateAsync(item);
                    GenItem read = await crudder.SelectByPrimaryKeyAsync(item.Id) ?? throw new InvalidOperationException("The row was not read");
                    return $"{insertedText} | {updated} {read.Mood} {read.Data} {read.Code} {read.OpensAt:HH:mm} {string.Join(",", read.Moods ?? [])}";
                }

                public static async Task<string> LoadAsync(QuerySession session, string? schema)
                {
                    GenItemCrudder crudder = new CrudderFactory(session, new TableMapFactory(session, schema)).Create<GenItemCrudder>();
                    GenItem CreateItem(string name, string? data) => new() { Name = name, Data = data, Mood = GenItemEnums.Mood.Sad, Code = "X2", Address = IPAddress.Parse("10.0.0.2"), OpensAt = new TimeOnly(8, 15), Token = Guid.NewGuid() };
                    int unnested = await crudder.BulkInsertUnnestAsync([CreateItem("u1", "{\"b\": 1}"), CreateItem("u2", null)]);
                    GenItem withArray = CreateItem("c1", "{\"b\": 1}");
                    if (schema != null)
                    {
                        withArray.Moods = ["sad", "happy"];
                    }
                    int copied = await crudder.BulkCopyAsync([withArray, CreateItem("c2", null)]);
                    string refused = "";
                    try
                    {
                        await crudder.BulkInsertUnnestAsync([new GenItem { Name = "u3", Mood = GenItemEnums.Mood.Sad, Moods = ["sad"] }]);
                    }
                    catch (NotSupportedException)
                    {
                        refused = "refused";
                    }
                    long written = await crudder.CountWhereAsync(crudder.Table.Mood.EqualTo(GenItemEnums.Mood.Sad));
                    return $"{unnested} {copied} {refused} {written}";
                }
            }
            """;
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("GeneratedPostgreSql", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(runner)), trustedAssemblies.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream assemblyStream = new();
        EmitResult emitted = compilation.Emit(assemblyStream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        Assembly generated = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(assemblyStream.ToArray()));
        MethodInfo run = generated.GetType("Gen.Data.Runner")?.GetMethod("RunAsync") ?? throw new InvalidOperationException("The runner was not compiled");

        //inserisco, aggiorno e rileggo la riga con i valori che richiedono il cast, prima nello schema corrente e poi nell'altro
        const string EXPECTED = "1 1 3 True | 1 Sad {\"a\": 2} X1 09:30 happy,sad";
        Assert.Equal(EXPECTED, await (Task<string>)(run.Invoke(null, [session, null]) ?? throw new InvalidOperationException("The runner returned nothing")));
        Assert.Equal(EXPECTED, await (Task<string>)(run.Invoke(null, [session, "gen_tenant"]) ?? throw new InvalidOperationException("The runner returned nothing")));

        //carico altre righe con unnest e con COPY, che devono convertire gli stessi valori
        MethodInfo load = generated.GetType("Gen.Data.Runner")?.GetMethod("LoadAsync") ?? throw new InvalidOperationException("The runner was not compiled");
        Assert.Equal("2 2 refused 5", await (Task<string>)(load.Invoke(null, [session, null]) ?? throw new InvalidOperationException("The runner returned nothing")));
        Assert.Equal("2 2 refused 5", await (Task<string>)(load.Invoke(null, [session, "gen_tenant"]) ?? throw new InvalidOperationException("The runner returned nothing")));
        Assert.Equal((2L, 2L), (await session.GetScalarAsync<long>("SELECT COUNT(*) FROM public.gen_item WHERE data = '{\"b\": 1}' AND code = 'X2'"), await session.GetScalarAsync<long>("SELECT COUNT(*) FROM gen_tenant.gen_item WHERE data IS NULL AND code = 'X2'")));
        Assert.Equal(1L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM gen_tenant.gen_item WHERE moods = '{sad,happy}'"));
        Assert.Equal((5L, 5L), (await session.GetScalarAsync<long>("SELECT COUNT(*) FROM public.gen_item"), await session.GetScalarAsync<long>("SELECT COUNT(*) FROM gen_tenant.gen_item")));
    }

    /// <summary>
    /// Checks that the code generated for citext and char(n) columns, also in arrays and in a domain, compares them with their own type and not as text: citext ignores the case, both use their index,
    /// a value too long is refused and not cut, and the type of the citext extension stays in its schema when the tables are in another one, also with an alias of the schema and a resolver that gives every schema to the tenant.
    /// </summary>
    [Fact]
    public async Task CaseInsensitiveAndFixedLengthTextsKeepTheirComparison()
    {
        //creo estensione e tabelle, anche in un altro schema, con un'altra data source, perché Npgsql legge i tipi alla prima connessione
        const string TABLES_SQL = "CREATE TABLE {0}.cast_account (email public.citext PRIMARY KEY, code char(5) NOT NULL UNIQUE, region public.cast_region NULL, tags public.citext[] NULL, codes char(5)[] NULL, regions public.cast_region[] NULL); CREATE TABLE {0}.cast_order (id integer PRIMARY KEY, account_code char(5) NOT NULL REFERENCES {0}.cast_account (code))";
        await using (NpgsqlDataSource setupDataSource = NpgsqlDataSource.Create(db.ConnectionString))
        {
            await using QuerySession setupSession = new(setupDataSource, PostgreSqlDialect.Instance);
            await setupSession.ExecuteAsync("CREATE EXTENSION IF NOT EXISTS citext SCHEMA public; CREATE DOMAIN public.cast_region AS char(5); CREATE SCHEMA cast_tenant");
            await setupSession.ExecuteAsync(string.Format(TABLES_SQL, "public"));
            await setupSession.ExecuteAsync(string.Format(TABLES_SQL, "cast_tenant"));
        }
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        try
        {
            DatabaseSchema schema = await new PostgreSqlSchemaReader(tableNames: ["cast_account", "cast_order"]).GetSchemaAsync(session);
            const string RUNNER = """
                using System;
                using System.Collections.Generic;
                using System.Data.Common;
                using System.Linq;
                using System.Threading.Tasks;
                using Casts.Data.Crudders;
                using Casts.Data.Entities;
                using Zenze.Orm;
                using Zenze.Orm.PostgreSql;
                using Zenze.Queries.Clauses;
                using Zenze.Queries.Modifiers;
                using Zenze.Queries.Sessions;
                using Zenze.Queries.Statements;
                using Zenze.Queries.Mapping;
                using Zenze.Queries.Predicates;

                public static class CastRunner
                {
                    public static async Task<string> RunAsync(QuerySession session, string? schema, bool isResolved)
                    {
                        CrudderFactory crudders = new(session, isResolved ? new TableMapFactory(session, null, _ => schema ?? "") : new TableMapFactory(session, schema));
                        CastAccountCrudder accounts = crudders.Create<CastAccountCrudder>();
                        CastAccount anna = new() { Email = "Anna@X.it", Code = "A1", Region = "R1", Tags = ["One"], Codes = ["C1"], Regions = ["R1"] };
                        await accounts.InsertAsync(anna);
                        await accounts.BulkInsertUnnestAsync([new CastAccount { Email = "Bea@X.it", Code = "B1", Region = "R2" }]);
                        await accounts.BulkCopyAsync([new CastAccount { Email = "Carl@X.it", Code = "C1", Region = "R3", Tags = ["Two"], Codes = ["C2"] }]);
                        CastOrderCrudder orders = crudders.Create<CastOrderCrudder>();
                        await orders.InsertManyAsync([new CastOrder { Id = 1, AccountCode = "A1" }, new CastOrder { Id = 2, AccountCode = "C1" }]);

                        //cerco con maiuscole diverse, per uguaglianza, in un elenco e per chiave
                        long equal = await accounts.CountWhereAsync(accounts.Table.Email.EqualTo("anna@x.it"));
                        long listed = await accounts.CountWhereAsync(accounts.Table.Email.In(["BEA@x.it", "CARL@x.it"]));
                        CastAccount byKey = await accounts.SelectByPrimaryKeyAsync("ANNA@X.IT") ?? throw new InvalidOperationException("The row was not read");
                        byKey.Region = "R9";
                        int updated = await accounts.UpdateAsync(byKey);
                        long coded = await accounts.CountWhereAsync(accounts.Table.Code.EqualTo("A1").AddAnd(accounts.Table.Region.EqualTo("R9")));
                        int related = (await accounts.GetRelatedCastOrderListByAccountCodeAsync(await accounts.SelectAllAsync())).Sum(group => group.Count());

                        //verifico che i due confronti usino l'indice della colonna
                        await session.ExecuteAsync("SET enable_seqscan = off");
                        int indexed = 0;
                        foreach (PredicateCollection where in new[] { accounts.Table.Email.EqualTo("anna@x.it"), accounts.Table.Code.EqualTo("A1") })
                        {
                            (string query, Dictionary<string, object?> parameters) = new SelectQuery().Select(accounts.Table.Region).From(accounts.Table).Where(where).GetQuery(session.Dialect);
                            List<string> plan = await session.GetRowsAsync("EXPLAIN " + query, reader => reader.GetString(0), parameters);
                            indexed += plan.Any(line => line.Contains("Index Cond")) ? 1 : 0;
                        }

                        //un valore troppo lungo è un errore, anche nel dominio, e non un testo tagliato
                        int refused = 0;
                        foreach (CastAccount tooLong in new[] { new CastAccount { Email = "d", Code = "1234567" }, new CastAccount { Email = "e", Code = "E1", Region = "1234567" } })
                        {
                            try
                            {
                                await accounts.InsertAsync(tooLong);
                            }
                            catch (DbException)
                            {
                                refused++;
                            }
                        }
                        return $"equal {equal} listed {listed} updated {updated} coded {coded} related {related} indexed {indexed} refused {refused}";
                    }
                }
                """;
            string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
            const string EXPECTED = "equal 1 listed 2 updated 1 coded 1 related 2 indexed 2 refused 2";
            foreach (bool isAliased in new[] { false, true })
            {
                //provo il codice senza alias nei due schemi e con il resolver, e quello con l'alias dello schema con il resolver, che lo risolve nel tenant
                ScaffoldingOptions options = new("Casts.Data", SchemaAliases: isAliased ? new Dictionary<string, string> { ["public"] = "tenant_#" } : null);
                IReadOnlyList<GeneratedFile> files = new CodeGenerator(options).CreateFiles(schema);
                CSharpCompilation compilation = CSharpCompilation.Create("CastModels" + isAliased, files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(RUNNER)), assemblies.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
                using MemoryStream stream = new();
                EmitResult emitted = compilation.Emit(stream);
                Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
                MethodInfo run = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(stream.ToArray())).GetType("CastRunner")?.GetMethod("RunAsync") ?? throw new InvalidOperationException("The runner was not compiled");
                foreach ((string? target, bool isResolved) in isAliased ? new (string?, bool)[] { ("cast_tenant", true) } : [(null, false), ("cast_tenant", false), ("cast_tenant", true)])
                {
                    await session.ExecuteAsync("TRUNCATE public.cast_order, public.cast_account, cast_tenant.cast_order, cast_tenant.cast_account");
                    Assert.Equal(EXPECTED, await (Task<string>)(run.Invoke(null, [session, target, isResolved]) ?? throw new InvalidOperationException("The runner returned nothing")));
                }
            }
        }
        finally
        {
            await session.ExecuteAsync("DROP SCHEMA cast_tenant CASCADE; DROP TABLE public.cast_order, public.cast_account; DROP DOMAIN public.cast_region");
        }
    }

    /// <summary>
    /// Checks that hostile texts used as values, names, aliases and tags are stored and read back as they are, and the table is not dropped.
    /// </summary>
    [Fact]
    public async Task HostileTextIsDataAndNotSql()
    {
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        await InjectionScenario.RunAsync(session);
    }

    /// <summary>
    /// Checks that a column of a type without a .NET one stops the scaffold with an error that says how to leave it out, and the column or its table can be left out.
    /// </summary>
    [Fact]
    public async Task LeavesOutColumnsOfUnsupportedTypes()
    {
        string connectionString = new NpgsqlConnectionStringBuilder(db.ConnectionString) { SearchPath = "ex_scaffold" }.ConnectionString;
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        await session.ExecuteAsync("CREATE SCHEMA ex_scaffold");
        await ExclusionScenario.RunAsync(session, "postgresql", connectionString, "point");
        await ExclusionScenario.RunExternalAsync(session, "postgresql", connectionString, "point");
    }

    /// <summary>
    /// Checks that the generated code writes with the upsert by key, refuses to change a row changed by someone else after it was read, reads one row at a time, views and objects from JSON; the command tells when the code does not match the database.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderUpsertsChecksTheVersionAndStreams()
    {
        string connectionString = new NpgsqlConnectionStringBuilder(db.ConnectionString) { SearchPath = "wr_scaffold" }.ConnectionString;
        await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
        await using QuerySession session = new(dataSource, PostgreSqlDialect.Instance);
        await session.ExecuteAsync("CREATE SCHEMA wr_scaffold");
        await GeneratedWritesScenario.RunAsync(session, "postgresql", connectionString, "INT GENERATED ALWAYS AS IDENTITY PRIMARY KEY", "INT GENERATED ALWAYS AS (qty * 2) STORED");
        await GeneratedReadsScenario.RunAsync(session, "postgresql", connectionString, "jsonb");
    }

    /// <summary>
    /// Checks that a transaction with an isolation level reads the changes of the others as that level says, the next one has the default again, and an action with a level joins only a transaction with the same level.
    /// </summary>
    [Fact]
    public async Task TransactionsUseTheIsolationLevelAsked()
    {
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(db.ConnectionString);
        await IsolationLevelScenario.RunJoinsAsync(source);
        await IsolationLevelScenario.RunReadsAsync(source, false);
    }

    /// <summary>
    /// Checks that a transaction waits for a lock as long as it asks and the wait ends with the transaction, also on the pooled connection.
    /// </summary>
    [Fact]
    public async Task TransactionWaitsForALockAsLongAsItAsks()
    {
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(db.ConnectionString);
        await LockWaitScenario.RunAsync(source, PostgreSqlDialect.Instance, "SHOW lock_timeout", "1s");
    }

    /// <summary>
    /// Checks that the actions registered before the commit run inside the transaction, in order and until none is left, and a failure commits nothing.
    /// </summary>
    [Fact]
    public async Task ActionsRunBeforeTheCommit()
    {
        //creo il tipo enum prima della data source del test, che legge i tipi del database alla prima connessione
        await using (NpgsqlDataSource setupSource = NpgsqlDataSource.Create(db.ConnectionString))
        {
            await using QuerySession setup = new(setupSource, PostgreSqlDialect.Instance);
            await setup.ExecuteAsync("DROP TABLE IF EXISTS template; DROP TYPE IF EXISTS template_status; CREATE TYPE template_status AS ENUM ('draft', 'published')");
        }
        await using NpgsqlDataSource source = NpgsqlDataSource.Create(db.ConnectionString);
        await BeforeCommitScenario.RunAsync(source, PostgreSqlDialect.Instance, "CREATE TABLE template (id integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, name varchar(50) NOT NULL UNIQUE, notes varchar(200) NULL, created_at timestamp NOT NULL, status template_status NOT NULL DEFAULT 'draft', updated_at timestamp NOT NULL DEFAULT now(), name_length integer GENERATED ALWAYS AS (char_length(name)) STORED)");
    }
}
