using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;
using Zenze.Cli;
using Zenze.Queries;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the scaffold command on tables with a column of a type without a .NET one, the same on every database: the error says how to leave it out, and leaving out the column or the table generates the rest
/// </summary>
public static class ExclusionScenario
{
    /// <summary>
    /// Creates the tables, runs the command with and without the exclusions and checks the generated code and what is refused
    /// </summary>
    /// <param name="session">The session on the database</param>
    /// <param name="provider">The provider of the command line</param>
    /// <param name="connectionString">The connection string</param>
    /// <param name="type">The type without a .NET one (e.g. geography)</param>
    /// <returns>The task</returns>
    public static async Task RunAsync(QuerySession session, string provider, string connectionString, string type)
    {
        string directory = Path.Combine(Path.GetTempPath(), "zenze-exclusion-" + Guid.NewGuid().ToString("N"));
        await session.ExecuteAsync($"CREATE TABLE ex_stores (id INT NOT NULL PRIMARY KEY, name VARCHAR(50) NOT NULL, place {type} NULL)");
        await session.ExecuteAsync($"CREATE TABLE ex_sites (id INT NOT NULL PRIMARY KEY, store_id INT NULL, area {type} NOT NULL, FOREIGN KEY (store_id) REFERENCES ex_stores (id))");

        //genero solo le tabelle della prova, escludendo quelle lasciate dagli altri test
        ScaffoldArguments Parse(params string[] options) => ScaffoldArguments.Parse(["scaffold", "--provider", provider, "--output", directory, "--namespace", "Shop.Data", .. options], connectionString);
        try
        {
            NotSupportedException error = await Assert.ThrowsAsync<NotSupportedException>(() => ScaffoldRunner.RunAsync(Parse(), new StringWriter()));
            Assert.Contains("--exclude-column ex_sites.area", error.Message);
            Assert.Contains("--exclude-table ex_sites", error.Message);

            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse("--exclude-table", "ex_sites", "--exclude-column", "EX_stores.place", "--exclude-column", "ex_stores.place"), new StringWriter()));
            string store = await File.ReadAllTextAsync(Path.Combine(directory, "Entities", "Generated", "ExStores.g.cs"));
            Assert.Contains("string Name", store);
            Assert.DoesNotContain("Place", store);
            Assert.DoesNotContain(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories), path => Path.GetFileName(path).StartsWith("ExSites", StringComparison.Ordinal));

            //una colonna obbligatoria senza default si può togliere solo se non si generano gli insert, e una chiave o un nome sbagliato mai
            string[] both = ["--exclude-column", "ex_stores.place", "--exclude-column", "ex_sites.area"];
            Assert.Contains("--mode query", (await Assert.ThrowsAsync<InvalidOperationException>(() => ScaffoldRunner.RunAsync(Parse(both), new StringWriter()))).Message);
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse([.. both, "--mode", "query"]), new StringWriter()));
            Assert.DoesNotContain("area", await File.ReadAllTextAsync(Path.Combine(directory, "TableMaps", "ExSitesTableMap.g.cs")));
            foreach (string column in new[] { "ex_stores.id", "ex_sites.store_id", "ex_stores.missing", "other.ex_stores.name" })
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => ScaffoldRunner.RunAsync(Parse([.. both, "--mode", "query", "--exclude-column", column]), new StringWriter()));
            }
        }
        finally
        {
            await session.ExecuteAsync("DROP TABLE ex_sites");
            await session.ExecuteAsync("DROP TABLE ex_stores");
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    /// <summary>
    /// Runs the command on a table that refers to one of another schema with such a column: the error names the column with its schema, and leaving it out that way generates both tables
    /// </summary>
    /// <param name="session">The session on the database</param>
    /// <param name="provider">The provider of the command line</param>
    /// <param name="connectionString">The connection string</param>
    /// <param name="type">The type without a .NET one</param>
    /// <returns>The task</returns>
    public static async Task RunExternalAsync(QuerySession session, string provider, string connectionString, string type)
    {
        string directory = Path.Combine(Path.GetTempPath(), "zenze-exclusion-" + Guid.NewGuid().ToString("N"));
        await session.ExecuteAsync("CREATE SCHEMA ex_geo");
        await session.ExecuteAsync($"CREATE TABLE ex_geo.ex_places (id INT NOT NULL PRIMARY KEY, area {type} NULL)");
        await session.ExecuteAsync("CREATE TABLE ex_shops (id INT NOT NULL PRIMARY KEY, place_id INT NULL REFERENCES ex_geo.ex_places (id))");
        ScaffoldArguments Parse(params string[] options) => ScaffoldArguments.Parse(["scaffold", "--provider", provider, "--output", directory, "--namespace", "Shop.Data", .. options], connectionString);
        try
        {
            NotSupportedException error = await Assert.ThrowsAsync<NotSupportedException>(() => ScaffoldRunner.RunAsync(Parse(), new StringWriter()));
            Assert.Contains("--exclude-column ex_geo.ex_places.area", error.Message);
            Assert.DoesNotContain("--exclude-table", error.Message);
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse("--exclude-column", "ex_geo.ex_places.area"), new StringWriter()));
            Assert.DoesNotContain("Area", await File.ReadAllTextAsync(Path.Combine(directory, "Entities", "Generated", "ExPlaces.g.cs")));
        }
        finally
        {
            await session.ExecuteAsync("DROP TABLE ex_shops");
            await session.ExecuteAsync("DROP TABLE ex_geo.ex_places");
            await session.ExecuteAsync("DROP SCHEMA ex_geo");
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
