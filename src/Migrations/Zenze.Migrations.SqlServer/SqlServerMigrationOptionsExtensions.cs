namespace Zenze.Migrations.SqlServer;

/// <summary>
/// Chooses SQL Server as the database of the migrations
/// </summary>
public static class SqlServerMigrationOptionsExtensions
{
    /// <summary>
    /// Provides the registration of the database on the migration options
    /// </summary>
    /// <param name="options">The options of the migrations</param>
    extension(MigrationOptions options)
    {
        /// <summary>
        /// Makes the migrations use the history and the lock of SQL Server (<see cref="SqlServerMigrationStore"/>)
        /// </summary>
        /// <returns>The options</returns>
        public MigrationOptions UseSqlServer()
        {
            options.CreateStore = (session, migrationOptions) => new SqlServerMigrationStore(session, migrationOptions);
            return options;
        }
    }
}
