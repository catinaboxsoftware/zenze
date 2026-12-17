# Migrations

**English** · [Italiano](../it/migrations.md)

[← Zenze](../../README.md) · [Documentation](README.md)

Zenze.Migrations applies the SQL scripts you write, in order, to the databases registered with Zenze; after a change of the schema, `zenze scaffold` updates the code. The scripts are not generated from the code: the schema stays yours, written in SQL. Add the package of your database:

```bash
dotnet add package Zenze.Migrations.MySql        # MySQL
dotnet add package Zenze.Migrations.MariaDb      # MariaDB, on top of the MySQL one
dotnet add package Zenze.Migrations.PostgreSql   # PostgreSQL
dotnet add package Zenze.Migrations.Sqlite       # SQLite
dotnet add package Zenze.Migrations.SqlServer    # SQL Server
```

**The scripts.** One file for each change, in a directory: `1_users.sql`, `2_orders.sql`, `10_order_notes.sql`. A file is named `N.sql` or `N_name.sql`, with a name of letters, digits, `.`, `-` and `_`; other files are left out (also `3_add users.sql`), two files with the same number are refused. The number sets the order (10 comes after 2): a new script with a number lower than one already applied still runs, after it, so number each new script after the last one. A script is plain SQL, also more statements, in UTF-8. On SQL Server a script can be divided with lines that contain only `GO`, as in its tools (a `CREATE VIEW` must be alone between two of them); all the parts run in the same transaction. A script already applied is never changed: write a new one. The SHA-256 is of the file as it is, line endings included: keep them fixed (e.g. with `.gitattributes`), or a checkout with other line endings sees every script as changed.

**What happens on each database.**
- The history table (`_zenze_migration` by default) keeps the number, the SHA-256 and the time of every script applied; it is created when missing.
- Before running anything, every script applied must still be in the directory and unchanged: otherwise the migrations stop with a `MigrationException`.
- Each new script runs in a transaction with its row of the history. On PostgreSQL, SQLite and SQL Server a script that fails is undone; MySQL and MariaDB commit the DDL statements by themselves, so keep one change of the schema for each script.
- A lock keeps two instances from migrating at once: a named lock of the whole server on MySQL and MariaDB, an advisory lock of the whole database on PostgreSQL (also across its schemas), an application lock of the database on SQL Server. On MySQL and MariaDB instances that migrate different databases of the same server wait for each other: a different `LockName` keeps them apart. On SQLite each script takes the database in turn, and a script applied meanwhile is skipped.

**At startup**, before the application serves requests: an error stops the start, so the application never runs on a database not migrated.

```csharp
// Program.cs
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMySql("Shop")
    .AddZenzeOrm();
WebApplication app = builder.Build();

// the scripts of the Migrations folder, applied to the database registered without a key
MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UseMySql();
await app.ApplyZenzeMigrationsAsync(migrations);

app.Run();
```

On MariaDB add `Zenze.Migrations.MariaDb` and choose it with `UseMariaDb()`, as you register the database with `AddZenzeMariaDb`.

**More databases and tenants.** Pass the keys of the databases to migrate: `null` is the database registered without a key. A registration with `KeyedService.AnyKey` resolves a key when it is asked for, but cannot list the keys: the application lists its tenants.

```csharp
// Program.cs: the database without a key, "common" and the tenants listed by the application (e.g. read from "common")
// TenantDirectory: the service that resolves a key to its server and schema (see Tenants chosen at runtime by key)
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMySql("Shop");
builder.AddKeyedZenzeMySql(KeyedService.AnyKey, (provider, key) => provider.GetRequiredService<TenantDirectory>().GetTarget($"{key}"));
WebApplication app = builder.Build();

string[] tenants = ["tenant_foo_0042", "tenant_bar_0001"];
MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UseMySql();
IReadOnlyDictionary<string, int> applied = await app.ApplyZenzeMigrationsAsync(migrations, [null, "common", .. tenants]);   // scripts applied, by database
```

Each database gets its own scope, with the session and the schema of its registration; the databases before an error stay migrated.

| Option | Meaning |
|---|---|
| `Directory` | The directory of the scripts. |
| `TableName` | The history table, `_zenze_migration` by default: set it to keep an existing history. |
| `LockName` | The name of the lock, `zenze_migration` by default. |
| `LockTimeout` | How long to wait for the lock held by another instance, 30 seconds by default. |
| `BeforeApply` | A function run on each database before its scripts, outside the lock. |

**From the command line**, with the same provider and connection as `zenze scaffold`:

```bash
zenze migrate --provider mysql --directory Migrations   # the connection from ZENZE_CONNECTION
```

`--schema` runs the scripts in another schema (the database on MySQL and MariaDB), `--table`, `--lock-name` and `--lock-timeout` set the history table and the lock. `--schema` is refused on SQLite and on SQL Server, which cannot change the schema of a session: write it in the names of the scripts. The exit code is 0 on success, 1 for errors of the connection, the database, the scripts or the lock, 2 for wrong options of the command.
