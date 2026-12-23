using System;
using System.Linq;
using Xunit;
using Zenze.Orm.MySql;
using Zenze.Orm.PostgreSql;
using Zenze.Orm.Sqlite;
using Zenze.Orm.SqlServer;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Providers.SqlServer;

namespace Zenze.Tests;

/// <summary>
/// Checks that only the packages named after a driver depend on it
/// </summary>
public sealed class DriverDependencyTests
{
    /// <summary>
    /// Checks that the dialects and the crudder extensions do not reference any ADO.NET driver
    /// </summary>
    /// <param name="type">A type of the package</param>
    [Theory]
    [InlineData(typeof(MySqlDialect))]
    [InlineData(typeof(MariaDbDialect))]
    [InlineData(typeof(PostgreSqlDialect))]
    [InlineData(typeof(SqliteDialect))]
    [InlineData(typeof(SqlServerDialect))]
    [InlineData(typeof(MySqlCrudderExtensions))]
    [InlineData(typeof(PostgreSqlCrudderExtensions))]
    [InlineData(typeof(SqliteCrudderExtensions))]
    [InlineData(typeof(SqlServerCrudderExtensions))]
    public void PackagesWithoutADriverNameReferenceNoDriver(Type type) => Assert.DoesNotContain(type.Assembly.GetReferencedAssemblies(), reference => reference.Name is "MySqlConnector" or "Npgsql" or "Microsoft.Data.Sqlite" or "Microsoft.Data.SqlClient");

    /// <summary>
    /// Checks that the registration extensions are in the packages named after their driver, which reference it
    /// </summary>
    /// <param name="type">The registration extensions</param>
    /// <param name="driver">The assembly of the driver</param>
    [Theory]
    [InlineData(typeof(MySqlHostApplicationBuilderExtensions), "MySqlConnector")]
    [InlineData(typeof(MariaDbHostApplicationBuilderExtensions), "MySqlConnector")]
    [InlineData(typeof(PostgreSqlHostApplicationBuilderExtensions), "Npgsql")]
    [InlineData(typeof(SqliteHostApplicationBuilderExtensions), "Microsoft.Data.Sqlite")]
    [InlineData(typeof(SqlServerHostApplicationBuilderExtensions), "Microsoft.Data.SqlClient")]
    public void RegistrationPackagesReferenceTheirDriver(Type type, string driver)
    {
        Assert.Contains(type.Assembly.GetReferencedAssemblies().Select(reference => reference.Name), name => name == driver);
        Assert.EndsWith(driver.Replace(".", ""), type.Assembly.GetName().Name);
    }
}
