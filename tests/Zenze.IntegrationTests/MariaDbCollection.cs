using Xunit;

namespace Zenze.IntegrationTests;

/// <summary>
/// Shares one MariaDB server among all the integration tests of the "mariadb" collection.
/// </summary>
[CollectionDefinition("mariadb")]
public sealed class MariaDbCollection : ICollectionFixture<MariaDbFixture>;
