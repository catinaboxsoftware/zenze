using Xunit;

namespace Zenze.IntegrationTests;

/// <summary>
/// Shares one MySQL server among all the integration tests of the "mysql" collection.
/// </summary>
[CollectionDefinition("mysql")]
public sealed class MySqlCollection : ICollectionFixture<MySqlFixture>;
