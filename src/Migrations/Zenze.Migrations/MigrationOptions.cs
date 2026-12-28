using System;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Sessions;

namespace Zenze.Migrations;

/// <summary>
/// Represents the options of the migrations: where the scripts are, the history table, the lock between instances and a function to run before them
/// </summary>
public sealed class MigrationOptions
{
    /// <summary>
    /// Gets or sets the directory of the scripts: the files <c>N.sql</c> or <c>N_name.sql</c>, applied in the order of their number <c>N</c>
    /// </summary>
    public string Directory { get; set; } = "";

    /// <summary>
    /// Gets or sets the table of the scripts applied, created in each database when missing; <c>_zenze_migration</c> by default
    /// </summary>
    public string TableName { get; set; } = "_zenze_migration";

    /// <summary>
    /// Gets or sets the name of the lock that keeps two instances from migrating the same database at once (on MySQL and MariaDB a server-wide named lock,
    /// on PostgreSQL an advisory lock, on SQL Server an application lock of the database); <c>zenze_migration</c> by default
    /// </summary>
    public string LockName { get; set; } = "zenze_migration";

    /// <summary>
    /// Gets or sets how long to wait for the lock held by another instance; 30 seconds by default
    /// </summary>
    public TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the function that creates the store of the database, set by the package of the database (e.g. <c>UseMySql()</c> of Zenze.Migrations.MySql)
    /// </summary>
    public Func<QuerySession, MigrationOptions, MigrationStoreBase>? CreateStore { get; set; }

    /// <summary>
    /// Gets or sets a function run on each database before its scripts, outside the lock, e.g. to prepare a database created before the migrations; null for none
    /// </summary>
    public Func<MigrationTarget, CancellationToken, Task>? BeforeApply { get; set; }
}
