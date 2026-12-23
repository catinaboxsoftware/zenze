using System;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Cli;
using Zenze.Migrations;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Queries.Dialects;

namespace Zenze.Tests;

/// <summary>
/// Protects the arguments of zenze migrate and the reading of the scripts: the files N.sql and N_name.sql in the order of N, the others left out, two equal numbers refused.
/// </summary>
public sealed class MigrateArgumentsTests
{
    /// <summary>
    /// Checks that the options are read, with the defaults of the history table and of the lock; wrong or missing options are refused.
    /// </summary>
    [Fact]
    public void ReadsTheOptions()
    {
        MigrateArguments arguments = MigrateArguments.Parse(["migrate", "--provider", "MariaDB", "--directory", "Migrations", "--schema", "tenant_1", "--table", "_app_migration", "--lock-name", "app_migration", "--lock-timeout", "5"], "Server=env");
        Assert.Equal(("Server=env", "mariadb", "Migrations", "tenant_1", "_app_migration", "app_migration", TimeSpan.FromSeconds(5)), (arguments.ConnectionString, arguments.Provider, arguments.Directory, arguments.Schema, arguments.TableName, arguments.LockName, arguments.LockTimeout));
        MigrateArguments defaults = MigrateArguments.Parse(["migrate", "--provider", "sqlite", "--directory", "M", "--connection", "Data Source=a.db"], null);
        Assert.Equal((null, "_zenze_migration", "zenze_migration", TimeSpan.FromSeconds(30)), (defaults.Schema, defaults.TableName, defaults.LockName, defaults.LockTimeout));

        Assert.Throws<ArgumentException>(() => MigrateArguments.Parse(["migrate", "--provider", "sqlite", "--directory", "M"], null));
        Assert.Throws<ArgumentException>(() => MigrateArguments.Parse(["migrate", "--provider", "oracle", "--directory", "M"], "x"));
        Assert.Throws<ArgumentException>(() => MigrateArguments.Parse(["migrate", "--provider", "sqlite"], "x"));
        Assert.Throws<ArgumentException>(() => MigrateArguments.Parse(["migrate", "--provider", "sqlite", "--directory", "M", "--lock-timeout", "-1"], "x"));
        Assert.Throws<ArgumentException>(() => MigrateArguments.Parse(["scaffold", "--provider", "sqlite", "--directory", "M"], "x"));
    }

    /// <summary>
    /// Checks that MySQL and MariaDB are two providers of the command line: each one opens its connection with its own dialect, which differ in how they write and count the rows they skip.
    /// </summary>
    [Fact]
    public async Task MySqlAndMariaDbHaveTheirOwnDialect()
    {
        (DbDataSource mySqlSource, SqlDialectBase mySql) = ProviderConnections.Create("mysql", "Server=x", false);
        await using (mySqlSource)
        {
            Assert.Same(MySqlDialect.Instance, mySql);
        }
        (DbDataSource mariaDbSource, SqlDialectBase mariaDb) = ProviderConnections.Create("mariadb", "Server=x", false);
        await using (mariaDbSource)
        {
            Assert.Same(MariaDbDialect.Instance, mariaDb);
        }
    }

    /// <summary>
    /// Checks that the scripts are read in the order of their number, as numbers and not as text; files with another name are left out, two equal numbers are refused.
    /// </summary>
    [Fact]
    public async Task ReadsTheScriptsInOrder()
    {
        string directory = Path.Combine(Path.GetTempPath(), "zenze-scripts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            foreach (string name in new[] { "10_c.sql", "2.sql", "1_a-b.c.sql", "readme.sql", "x_1.sql", "3_.sql" })
            {
                await File.WriteAllTextAsync(Path.Combine(directory, name), "SELECT 1");
            }
            MigrationRunner runner = new(new MigrationOptions { Directory = directory });
            Assert.Equal(new[] { "1_a-b.c.sql", "2.sql", "10_c.sql" }, (await runner.GetScriptsAsync()).Select(script => script.FileName));

            await File.WriteAllTextAsync(Path.Combine(directory, "02_twin.sql"), "SELECT 1");
            await Assert.ThrowsAsync<MigrationException>(() => runner.GetScriptsAsync());
            await Assert.ThrowsAsync<DirectoryNotFoundException>(() => new MigrationRunner(new MigrationOptions { Directory = directory + "-missing" }).GetScriptsAsync());
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
