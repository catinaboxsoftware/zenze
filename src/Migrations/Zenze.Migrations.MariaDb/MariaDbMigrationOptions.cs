namespace Zenze.Migrations.MariaDb;

/// <summary>
/// Chooses MariaDB as the database of the migrations
/// </summary>
public static class MariaDbMigrationOptions
{
    extension(MigrationOptions options)
    {
        /// <summary>
        /// Chooses MariaDB: the history table and the named lock of the server
        /// </summary>
        /// <returns>The options</returns>
        public MigrationOptions UseMariaDb()
        {
            options.CreateStore = (session, migrationOptions) => new MariaDbMigrationStore(session, migrationOptions);
            return options;
        }
    }
}
