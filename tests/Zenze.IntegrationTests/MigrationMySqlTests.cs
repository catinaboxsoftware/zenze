using System;
using System.IO;
using System.Threading.Tasks;
using MySqlConnector;
using Xunit;
using Zenze.Migrations;
using Zenze.Migrations.MySql;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the migrations on a real MySQL server: the scripts in the database of the connection and in another database (the schema), and the lock held by another instance
/// </summary>
/// <param name="db">The MySQL server shared by the collection</param>
[Collection("mysql")]
public sealed class MigrationMySqlTests(MySqlFixture db)
{
    /// <summary>
    /// Checks that the scripts are applied once and in order, in the database of the connection and in another database given as schema; a changed, missing, twin or failing script is refused.
    /// </summary>
    [Fact]
    public async Task MigrationsApplyTheScripts()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using (QuerySession session = new(dataSource, MySqlDialect.Instance))
        {
            await session.ExecuteAsync("DROP TABLE IF EXISTS _mysql_migration, mig_items");
            await MigrationScenario.RunAsync(session, options => options.UseMySql(), "_mysql_migration", "mig_items");
        }

        //gli script girano nel database dato come schema, dove viene creata anche la storia; uso root, che può creare un altro database sullo stesso server
        await using MySqlDataSource rootDataSource = new(new MySqlConnectionStringBuilder(db.ConnectionString) { UserID = "root" }.ConnectionString);
        await using QuerySession schemaSession = new(rootDataSource, MySqlDialect.Instance);
        await schemaSession.ExecuteAsync("DROP DATABASE IF EXISTS zenze_migrations; CREATE DATABASE zenze_migrations");
        await MigrationScenario.RunAsync(schemaSession, options => options.UseMySql(), "_schema_migration", "mig_schema_items", "zenze_migrations");
        Assert.Equal(4L, await schemaSession.GetScalarAsync<long>("SELECT COUNT(*) FROM zenze_migrations._schema_migration"));
        await schemaSession.ExecuteAsync("DROP DATABASE zenze_migrations");
    }

    /// <summary>
    /// Checks that a script that ends with spaces or NUL characters after its last statement is applied, since the database would refuse them as an empty query.
    /// </summary>
    [Fact]
    public async Task ScriptsWithTrailingNulCharactersAreApplied()
    {
        string directory = Path.Combine(Path.GetTempPath(), "zenze-nul-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "1_create.sql"), "CREATE TABLE nul_items (id int PRIMARY KEY);\n \0");
            await using MySqlDataSource dataSource = new(db.ConnectionString);
            await using QuerySession session = new(dataSource, MySqlDialect.Instance);
            MigrationRunner runner = new(new MigrationOptions { Directory = directory, TableName = "_nul_migration" }.UseMySql());
            Assert.Equal(1, await runner.ApplyAsync(new MigrationTarget("test", session)));
            Assert.Equal(1L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'nul_items'"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Checks that while another instance holds the lock of the migrations, a migration waits for it up to the timeout, then stops without running scripts.
    /// </summary>
    [Fact]
    public async Task MigrationsWaitForTheLock()
    {
        string directory = Path.Combine(Path.GetTempPath(), "zenze-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(directory, "1_create.sql"), "CREATE TABLE lock_items (id int PRIMARY KEY)");
            await using MySqlDataSource dataSource = new(db.ConnectionString);
            await using QuerySession holder = new(dataSource, MySqlDialect.Instance);
            await using QuerySession session = new(dataSource, MySqlDialect.Instance);
            Assert.Equal(1L, await holder.GetScalarAsync<long>("SELECT GET_LOCK('held_migration', 0)"));
            MigrationRunner runner = new(new MigrationOptions { Directory = directory, TableName = "_lock_migration", LockName = "held_migration", LockTimeout = TimeSpan.FromSeconds(1) }.UseMySql());
            await Assert.ThrowsAsync<MigrationException>(() => runner.ApplyAsync(new MigrationTarget("test", session)));
            Assert.Equal(0L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'lock_items'"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
