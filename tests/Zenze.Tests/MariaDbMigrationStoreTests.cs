using Xunit;
using Zenze.Migrations;
using Zenze.Migrations.MariaDb;
using Zenze.Migrations.MySql;
using Zenze.Providers.MariaDb;
using Zenze.Queries.Sessions;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the choice of MariaDB for the migrations: the store is the one of MariaDB, which builds on the one of MySQL, and the choice of MySQL stays a different one.
/// </summary>
public sealed class MariaDbMigrationStoreTests
{
    /// <summary>
    /// Checks that UseMariaDb creates the MariaDB store, a MySQL store with the same lock and history; UseMySql creates the plain MySQL one.
    /// </summary>
    [Fact]
    public void UseMariaDbCreatesTheMariaDbStore()
    {
        QuerySession session = new(new RecordingDbSession(), MariaDbDialect.Instance);
        MigrationOptions mariaDb = new MigrationOptions().UseMariaDb();
        MigrationOptions mySql = new MigrationOptions().UseMySql();
        MigrationStoreBase? mariaDbStore = mariaDb.CreateStore?.Invoke(session, mariaDb);
        MigrationStoreBase? mySqlStore = mySql.CreateStore?.Invoke(session, mySql);
        Assert.IsType<MariaDbMigrationStore>(mariaDbStore);
        Assert.IsAssignableFrom<MySqlMigrationStore>(mariaDbStore);
        Assert.IsType<MySqlMigrationStore>(mySqlStore);
    }
}
