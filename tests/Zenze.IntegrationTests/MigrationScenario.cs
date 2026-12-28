using System;
using System.Data.Common;
using System.IO;
using System.Threading.Tasks;
using Xunit;
using Zenze.Migrations;
using Zenze.Queries.Sessions;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the migrations on a database, the same on every database: scripts applied once and in order, a new script applied later, a script changed or missing after it was applied,
/// two scripts with the same number and a script that fails, which is not written in the history
/// </summary>
public static class MigrationScenario
{
    /// <summary>
    /// Applies, applies again and checks the history of a directory of scripts on the database of a session
    /// </summary>
    /// <param name="session">The session on the database</param>
    /// <param name="useDatabase">Chooses the database of the migrations on the options (e.g. <c>options =&gt; options.UseMySql()</c>)</param>
    /// <param name="tableName">The history table, unique to the test</param>
    /// <param name="itemsTable">The table the scripts create, unique to the test</param>
    /// <param name="schema">The schema the scripts run in, or null</param>
    /// <returns>The task</returns>
    public static async Task RunAsync(QuerySession session, Func<MigrationOptions, MigrationOptions> useDatabase, string tableName, string itemsTable, string? schema = null)
    {
        string directory = Path.Combine(Path.GetTempPath(), "zenze-migrations-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            //applico due script, il secondo con più istruzioni, poi di nuovo: la seconda volta non applico niente
            await File.WriteAllTextAsync(Path.Combine(directory, "1_create.sql"), $"CREATE TABLE {itemsTable} (id int PRIMARY KEY, name varchar(20) NOT NULL)");
            await File.WriteAllTextAsync(Path.Combine(directory, "2_seed.sql"), $"INSERT INTO {itemsTable} (id, name) VALUES (1, 'a');\nINSERT INTO {itemsTable} (id, name) VALUES (2, 'b');");
            await File.WriteAllTextAsync(Path.Combine(directory, "notes.sql"), "this file is not a script");
            MigrationRunner runner = new(useDatabase(new MigrationOptions { Directory = directory, TableName = tableName, LockName = tableName, LockTimeout = TimeSpan.FromSeconds(2) }));
            MigrationTarget target = new("test", session) { Schema = schema };
            Assert.Equal(2, await runner.ApplyAsync(target));
            Assert.Equal(0, await runner.ApplyAsync(target));
            Assert.Equal(2L, await session.GetScalarAsync<long>($"SELECT COUNT(*) FROM {itemsTable}"));
            Assert.Equal(2L, await session.GetScalarAsync<long>($"SELECT COUNT(*) FROM {tableName}"));

            //un nuovo script viene applicato dopo gli altri
            await File.WriteAllTextAsync(Path.Combine(directory, "10_more.sql"), $"INSERT INTO {itemsTable} (id, name) VALUES (3, 'c')");
            Assert.Equal(1, await runner.ApplyAsync(target));

            //uno script che fallisce non entra nella storia e ferma le migrazioni; tolto, il database resta com'era
            string failing = Path.Combine(directory, "11_fails.sql");
            await File.WriteAllTextAsync(failing, $"INSERT INTO {itemsTable}_missing (id) VALUES (1)");
            await Assert.ThrowsAnyAsync<DbException>(() => runner.ApplyAsync(target));
            Assert.Equal(3L, await session.GetScalarAsync<long>($"SELECT COUNT(*) FROM {tableName}"));
            File.Delete(failing);

            //uno script applicato e poi cambiato, o tolto, ferma le migrazioni prima di eseguire qualsiasi script
            string seed = Path.Combine(directory, "2_seed.sql");
            string seedText = await File.ReadAllTextAsync(seed);
            await File.WriteAllTextAsync(seed, seedText + "\n");
            await File.WriteAllTextAsync(Path.Combine(directory, "12_after.sql"), $"INSERT INTO {itemsTable} (id, name) VALUES (4, 'd')");
            MigrationException changed = await Assert.ThrowsAsync<MigrationException>(() => runner.ApplyAsync(target));
            Assert.Contains("2_seed.sql", changed.Message);
            File.Delete(seed);
            await Assert.ThrowsAsync<MigrationException>(() => runner.ApplyAsync(target));
            Assert.Equal(3L, await session.GetScalarAsync<long>($"SELECT COUNT(*) FROM {itemsTable}"));
            await File.WriteAllTextAsync(seed, seedText);

            //due script con lo stesso numero vengono rifiutati
            await File.WriteAllTextAsync(Path.Combine(directory, "12_twin.sql"), "SELECT 1");
            await Assert.ThrowsAsync<MigrationException>(() => runner.ApplyAsync(target));
            File.Delete(Path.Combine(directory, "12_twin.sql"));
            Assert.Equal(1, await runner.ApplyAsync(target));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
