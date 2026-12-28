namespace Zenze.Migrations.Sqlite;

/// <summary>
/// Chooses SQLite as the database of the migrations
/// </summary>
public static class SqliteMigrationOptionsExtensions
{
    /// <summary>
    /// Provides the registration of the database on the migration options
    /// </summary>
    /// <param name="options">The options of the migrations</param>
    extension(MigrationOptions options)
    {
        /// <summary>
        /// Makes the migrations use the history and the lock of SQLite (<see cref="SqliteMigrationStore"/>)
        /// </summary>
        /// <returns>The options</returns>
        public MigrationOptions UseSqlite()
        {
            options.CreateStore = (session, migrationOptions) => new SqliteMigrationStore(session, migrationOptions);
            return options;
        }
    }
}
