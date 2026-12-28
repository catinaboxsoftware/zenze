using Zenze.Migrations.MySql;
using Zenze.Queries.Sessions;

namespace Zenze.Migrations.MariaDb;

/// <summary>
/// Represents the history and the lock of the migrations on MariaDB: the ones of MySQL, which MariaDB runs as they are, kept in a type of their own as the provider of the dialect is
/// </summary>
/// <param name="session">The session on the database</param>
/// <param name="options">The options of the migrations</param>
public sealed class MariaDbMigrationStore(QuerySession session, MigrationOptions options) : MySqlMigrationStore(session, options);
