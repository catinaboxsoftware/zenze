using Xunit;

namespace Zenze.IntegrationTests;

/// <summary>
/// Shares one PostgreSQL server among all the integration tests of the "postgresql" collection.
/// </summary>
[CollectionDefinition("postgresql")]
public sealed class PostgreSqlCollection : ICollectionFixture<PostgreSqlFixture>;
