namespace Zenze.Migrations.MySql;

/// <summary>
/// Chooses MySQL as the database of the migrations
/// </summary>
public static class MySqlMigrationOptions
{
    extension(MigrationOptions options)
    {
        /// <summary>
        /// Makes the migrations use the history and the lock of MySQL and MariaDB (<see cref="MySqlMigrationStore"/>)
        /// </summary>
        /// <returns>The options</returns>
        public MigrationOptions UseMySql()
        {
            options.CreateStore = (session, migrationOptions) => new MySqlMigrationStore(session, migrationOptions);
            return options;
        }
    }
}
