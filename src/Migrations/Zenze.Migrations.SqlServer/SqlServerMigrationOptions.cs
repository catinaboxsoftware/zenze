namespace Zenze.Migrations.SqlServer;

/// <summary>
/// Chooses SQL Server as the database of the migrations
/// </summary>
public static class SqlServerMigrationOptions
{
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
