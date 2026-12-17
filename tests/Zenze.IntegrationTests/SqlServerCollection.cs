using Xunit;

namespace Zenze.IntegrationTests;

/// <summary>
/// Shares one SQL Server among all the integration tests of the "sqlserver" collection.
/// </summary>
[CollectionDefinition("sqlserver")]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>;
