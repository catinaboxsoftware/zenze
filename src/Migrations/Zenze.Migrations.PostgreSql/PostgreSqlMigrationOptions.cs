namespace Zenze.Migrations.PostgreSql;

/// <summary>
/// Chooses PostgreSQL as the database of the migrations
/// </summary>
public static class PostgreSqlMigrationOptions
{
    extension(MigrationOptions options)
    {
        /// <summary>
        /// Makes the migrations use the history and the lock of PostgreSQL (<see cref="PostgreSqlMigrationStore"/>)
        /// </summary>
        /// <returns>The options</returns>
        public MigrationOptions UsePostgreSql()
        {
            options.CreateStore = (session, migrationOptions) => new PostgreSqlMigrationStore(session, migrationOptions);
            return options;
        }
    }
}
