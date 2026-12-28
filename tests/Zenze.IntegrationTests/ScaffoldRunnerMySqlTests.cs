using System;
using System.IO;
using System.Threading.Tasks;
using MySqlConnector;
using Xunit;
using Zenze.Cli;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the scaffold command on a real MySQL server, from the connection string to the files written.
/// </summary>
/// <param name="db">The MySQL server shared by the collection</param>
[Collection("mysql")]
public sealed class ScaffoldRunnerMySqlTests(MySqlFixture db)
{
    /// <summary>
    /// Gets the connection string of the server with the user that can create databases
    /// </summary>
    private string RootConnectionString => new MySqlConnectionStringBuilder(db.ConnectionString) { UserID = "root" }.ConnectionString;

    /// <summary>
    /// Imports a cross-schema foreign key model with its qualified GUID override without reading unrelated unsupported tables
    /// </summary>
    [Fact]
    public async Task ImportsQualifiedGuidOverridesForCrossSchemaModels()
    {
        const string ROOT = "zenze_relation_guid_root";
        const string SHARED = "zenze_relation_guid_shared";
        string directory = Path.Combine(Path.GetTempPath(), "zenze-guid-relations-" + Guid.NewGuid().ToString("N"));
        try
        {
            await CreateDatabaseAsync(SHARED, "CREATE TABLE profile (id CHAR(36) PRIMARY KEY); CREATE TABLE ignored (value GEOMETRY)");
            string connection = await CreateDatabaseAsync(ROOT, $"CREATE TABLE orders (id INT PRIMARY KEY, profile_id CHAR(36), FOREIGN KEY (profile_id) REFERENCES {SHARED}.profile(id))");
            ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--connection", connection, "--output", directory, "--namespace", "GuidRelations.Data", "--guid", "orders.profile_id", "--guid", SHARED + ".profile.id", "--schema-alias", SHARED + "=common"], null);
            Assert.Equal(0, await ScaffoldRunner.RunAsync(arguments, new StringWriter()));
            Assert.Contains("public Guid Id", await File.ReadAllTextAsync(Path.Combine(directory, "Entities", "Generated", "Profile.g.cs")));
            Assert.Contains("DefaultSchema => \"common\"", await File.ReadAllTextAsync(Path.Combine(directory, "TableMaps", "ProfileTableMap.g.cs")));
            Assert.False(File.Exists(Path.Combine(directory, "Entities", "Generated", "Ignored.g.cs")));
            ScaffoldArguments unknown = arguments with { GuidColumns = [.. arguments.GuidColumns, "unread.profile.id"] };
            await Assert.ThrowsAsync<InvalidOperationException>(() => ScaffoldRunner.RunAsync(unknown, new StringWriter()));
        }
        finally
        {
            await RunRootAsync($"DROP DATABASE IF EXISTS {ROOT}; DROP DATABASE IF EXISTS {SHARED}");
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Creates a database of its own with the given tables, so that the scaffold reads only those: the shared database holds the tables of other tests, some without a primary key, which the scaffold refuses
    /// </summary>
    /// <param name="name">The name of the database</param>
    /// <param name="tablesSql">The statements that create the tables</param>
    /// <returns>The connection string of the new database</returns>
    private async Task<string> CreateDatabaseAsync(string name, string tablesSql)
    {
        await RunRootAsync($"DROP DATABASE IF EXISTS {name}; CREATE DATABASE {name}");
        string connectionString = new MySqlConnectionStringBuilder(RootConnectionString) { Database = name }.ConnectionString;
        await using MySqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        await using MySqlCommand command = new(tablesSql, connection);
        await command.ExecuteNonQueryAsync();
        return connectionString;
    }

    /// <summary>
    /// Runs statements on the server as the user that can create databases
    /// </summary>
    /// <param name="sql">The statements</param>
    private async Task RunRootAsync(string sql)
    {
        await using MySqlConnection connection = new(RootConnectionString);
        await connection.OpenAsync();
        await using MySqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Checks that the command reads the schema, writes the generated files with the GUID column asked for, reports the entity name of each table and the files written.
    /// </summary>
    [Fact]
    public async Task WritesTheCodeOfTheDatabase()
    {
        string connectionString = await CreateDatabaseAsync("zenze_scaffold_product", "CREATE TABLE scaffold_product (id INT AUTO_INCREMENT PRIMARY KEY, code CHAR(36) NOT NULL)");
        string directory = Path.Combine(Path.GetTempPath(), "zenze-" + Guid.NewGuid().ToString("N"));
        try
        {
            StringWriter output = new();
            ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--connection", connectionString, "--output", directory, "--namespace", "Shop.Data", "--singularize", "--guid", "scaffold_product.code"], null);

            Assert.Equal(0, await ScaffoldRunner.RunAsync(arguments, output));
            Assert.Contains("scaffold_product -> ScaffoldProduct", output.ToString());
            Assert.Contains("public Guid Code", await File.ReadAllTextAsync(Path.Combine(directory, "Entities", "Generated", "ScaffoldProduct.g.cs")));
            Assert.True(File.Exists(Path.Combine(directory, "Crudders", "ScaffoldProductCrudder.cs")));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            await RunRootAsync("DROP DATABASE IF EXISTS zenze_scaffold_product");
        }
    }

    /// <summary>
    /// Checks that a table passed with --exclude-table gets no code and is not reported; a name that is not a table is refused.
    /// </summary>
    [Fact]
    public async Task LeavesOutTheExcludedTables()
    {
        string connectionString = await CreateDatabaseAsync("zenze_scaffold_exclude", "CREATE TABLE scaffold_keep (id INT AUTO_INCREMENT PRIMARY KEY); CREATE TABLE scaffold_skip (id INT AUTO_INCREMENT PRIMARY KEY)");
        string directory = Path.Combine(Path.GetTempPath(), "zenze-" + Guid.NewGuid().ToString("N"));
        try
        {
            StringWriter output = new();
            ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--connection", connectionString, "--output", directory, "--namespace", "Shop.Data", "--exclude-table", "scaffold_skip"], null);

            Assert.Equal(0, await ScaffoldRunner.RunAsync(arguments, output));
            Assert.Contains("scaffold_keep -> ScaffoldKeep", output.ToString());
            Assert.DoesNotContain("scaffold_skip", output.ToString());
            Assert.False(File.Exists(Path.Combine(directory, "Crudders", "ScaffoldSkipCrudder.cs")));

            //un nome che non è una tabella è un errore
            ScaffoldArguments unknown = ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--connection", connectionString, "--output", directory, "--namespace", "Shop.Data", "--exclude-table", "no_such_table"], null);
            await Assert.ThrowsAsync<InvalidOperationException>(() => ScaffoldRunner.RunAsync(unknown, new StringWriter()));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            await RunRootAsync("DROP DATABASE IF EXISTS zenze_scaffold_exclude");
        }
    }

    /// <summary>
    /// Checks that a column of a type without a .NET one stops the scaffold with an error that says how to leave it out, and the column or its table can be left out.
    /// </summary>
    [Fact]
    public async Task LeavesOutColumnsOfUnsupportedTypes()
    {
        string connectionString = await CreateDatabaseAsync("zenze_scaffold_types", "SELECT 1");
        try
        {
            await using MySqlDataSource source = new(connectionString);
            await using QuerySession session = new(source, MySqlDialect.Instance);
            await ExclusionScenario.RunAsync(session, "mysql", connectionString, "point");
        }
        finally
        {
            await RunRootAsync("DROP DATABASE IF EXISTS zenze_scaffold_types");
        }
    }

    /// <summary>
    /// Checks that the generated code writes with the upsert by key, refuses to change a row changed by someone else after it was read, reads one row at a time, views and objects from JSON; the command tells when the code does not match the database.
    /// </summary>
    [Fact]
    public async Task GeneratedCrudderUpsertsChecksTheVersionAndStreams()
    {
        string connectionString = await CreateDatabaseAsync("zenze_writes", "SELECT 1");
        try
        {
            await using MySqlDataSource source = new(connectionString);
            await using QuerySession session = new(source, MySqlDialect.Instance);
            await GeneratedWritesScenario.RunAsync(session, "mysql", connectionString, "INT AUTO_INCREMENT PRIMARY KEY", "INT AS (qty * 2) VIRTUAL", "DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6) ON UPDATE CURRENT_TIMESTAMP(6)");
            await GeneratedReadsScenario.RunAsync(session, "mysql", connectionString, "JSON");
        }
        finally
        {
            await RunRootAsync("DROP DATABASE IF EXISTS zenze_writes");
        }
    }
}
