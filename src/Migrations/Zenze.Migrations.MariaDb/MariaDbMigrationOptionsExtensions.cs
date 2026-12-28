namespace Zenze.Migrations.MariaDb;

/// <summary>
/// Chooses MariaDB as the database of the migrations
/// </summary>
public static class MariaDbMigrationOptionsExtensions
{
    /// <summary>
    /// Provides the registration of the database on the migration options
    /// </summary>
    /// <param name="options">The options of the migrations</param>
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
