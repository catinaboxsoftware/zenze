# Changelog

What changes in each version of Zenze, for those who use it. While the version is 0.x the API can still change: what needs attention when you upgrade is under **Upgrading**.

## 0.13.0 - 2026-12-18

### Upgrading

- **The isolation level moved into `TransactionOptions`**, which can take more options later without changing your calls: write `RunInTransactionAsync(action, new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted })` and `BeginTransactionAsync(new TransactionOptions { ... })`.
- **`IExternalTransactionManager` has one `BeginAsync(TransactionOptions, CancellationToken)`**, in place of `BeginAsync(CancellationToken)` and `BeginAsync(IsolationLevel, CancellationToken)`: implement it, applying the isolation level of the options.
- **A class of yours that implements `IDbSession`** must implement `BeginTransactionAsync(TransactionOptions, ...)`, `RunInTransactionAsync(action, TransactionOptions, ...)`, `BeforeCommitAsync` and `AfterRollbackAsync`: the first two no longer have a default body. A decorator can derive from the new `DbSessionDecoratorBase` instead, which passes every call to the wrapped session, so that it does not need to change when `IDbSession` grows.
- When the action of `RunInTransactionAsync` fails, any error of the rollback that follows is ignored, to keep the error of the action: before, only `DbException` and `InvalidOperationException` were.
- **The optional values of `CommandOptions`, `BatchOptions`, `DbParameterValue`, `MigrationTarget` and `IndexHintClause` are properties**, so that a new option can be added without changing the calls: `new CommandOptions { Parameters = parameters, Prepare = true }`, `new BatchOptions { Prepare = true }`, `new DbParameterValue(value, DbType.String) { Size = 100 }`, `new MigrationTarget("main", session) { Schema = "tenant" }`. The required values stay in the constructor, and a dictionary of parameters still converts to options by itself. These records no longer deconstruct the optional values (`var (name, session, schema) = target` becomes `target.Schema`), and `CommandOptions` and `BatchOptions` have no `Deconstruct` at all.
- **`IColumnMap` is the abstract class `ColumnMap`**, which `ColumnMap<T>` derives from, and `IEntity<TEntity>` is gone: use `EntityBase<TEntity>`. A member added later reaches every column and entity without changing them. Generate the code again with `zenze scaffold`, and replace the two names in your own signatures: `ITableMap.Columns` and `PrimaryKey` now give `ColumnMap`, and `ColumnChange.Column` is a `ColumnMap`. The crudders require `where TEntity : EntityBase<TEntity>, new()`.
- `RunInTransactionAsync(action, null)` and `RunInTransactionAsync(action, default)` no longer compile, because the second argument can be the options or the handler: name it, `exceptionHandler: null`, or leave it out. The same holds for a method of the session assigned to `var` without a type, and for a search of the method by name with reflection.

### Added

- `BeforeCommitAsync` on the session: an action that runs inside the transaction, just before its commit, e.g. a hook that writes the rows it collected in one statement. If it throws, nothing is committed.
- `TransactionOptions`, the options of a transaction, for now its isolation level.
- `AfterRollbackAsync` on the session: an action that runs after the rollback, e.g. to delete a file already written. A commit drops it.
- `DbSessionDecoratorBase`, the base of the decorators of a session; `QuerySession` derives from it.
- An action before the commit cannot begin, commit or roll back the transaction, and after a failed one the transaction can only be rolled back.

## 0.12.0 - 2026-12-17

### Upgrading

- Your code does not change, with one exception: `RunInTransactionAsync(action, default)` no longer compiles, because `default` can be the handler or the level. Write `cancellationToken: default`, or leave it out.
- A class of yours that implements `IDbSession` or `IExternalTransactionManager` keeps working. When someone asks for an isolation level it throws a `NotSupportedException`, until you implement the new methods.

### Added

- The isolation level of a transaction: `BeginTransactionAsync(IsolationLevel.ReadCommitted)` and `RunInTransactionAsync(action, IsolationLevel.ReadCommitted)`.

## 0.11.0 - 2026-12-17

### Upgrading

- **SQL Server tables with a `rowversion` column:** once the code is generated again, `UpdateAsync` and `DeleteAsync` throw a `ConcurrencyException` when someone else changed the row after it was read. Before, they overwrote it.
- A hook can receive the new `CrudderAction.Upsert`. A class of yours that implements `IColumnMap` needs the new `IsConcurrencyToken`.
- The reads of `CrudderBase` moved to its new base class `ReaderBase`. Compile your project again: your code does not change.
- `Readers` is now a name of the generated code: a table called `readers` gives `ReadersEntity`, unless you choose its name with `--entity-name`.

### Added

- `zenze scaffold --check`, which fails when the generated code does not match the database, e.g. in a CI.
- `zenze scaffold --concurrency-column`: the updates and deletes of an entity refuse a row changed by someone else after it was read.
- `UpsertAsync` and `BulkUpsertAsync` on the crudder.
- `zenze scaffold --view`: a class and a reader for a database view, with the reads of a crudder.
- `zenze scaffold --json-column`: a column with JSON text as an object of a type of yours.
- `zenze guide` and `llms.txt`: a guide for the AI assistants that write code with Zenze.
- `SelectStreamingAllAsync`, `SelectStreamingWhereAsync` and `GetRowsStreamingAsync`, to read many rows one at a time without keeping them in memory.

### Fixed

- When a crudder rolls back its transaction (`InsertManyAsync` and `UpdateManyAsync`, or a write whose hook fails), the entities go back as they were, with their changes marked, so the write can be repeated.

### Documentation

- README: rows read by column name, a search with optional filters and the benchmark results on PostgreSQL.

## 0.10.0 - 2026-12-17

### Upgrading

- **PostgreSQL with `citext` or `char(n)` columns: generate the code again** with `zenze scaffold`. The old code compares them as `text`, so `citext` does not ignore the case and neither column uses its index.
- A hook receives the plain value of the primary key on PostgreSQL too, where it could be a cast expression.
- `LikePattern.Escape` also escapes `[`, a wildcard on SQL Server. The results do not change on the other databases.

### Added

- **SQL Server** (2019 and later): dialect, registration with Microsoft.Data.SqlClient, scaffold, migrations divided on `GO`, `InsertIdentityAsync` and `BulkCopyAsync`.
- `zenze scaffold --exclude-column`, for a column of a type without a .NET one.
- `OnConflictUpdate` and `OnConflictIgnore` with the columns of a generated map.
- `DbParameterValue`, to choose the type and the size of a parameter.
- A README for each package of a single database.

### Fixed

- `--exclude-table` also works for a table with a type that Zenze does not support.
- A crudder sorted by its primary key no longer writes the column twice in the ORDER BY.
- The related rows of many entities are read once when a value repeats in a column with a cast.
- `BulkCopyAsync` on PostgreSQL accepts arrays of `char(n)` and `citext`.
- A cloned query no longer shares its modifiers with the original.

## 0.9.0 - 2026-12-17

### Upgrading

- **The registration moved to the packages named after the driver.** Replace `Zenze.Providers.MySql` with `Zenze.Providers.MySql.MySqlConnector`, `Zenze.Providers.MariaDb` with `Zenze.Providers.MariaDb.MySqlConnector`, `Zenze.Providers.PostgreSql` with `Zenze.Providers.PostgreSql.Npgsql` and `Zenze.Providers.Sqlite` with `Zenze.Providers.Sqlite.MicrosoftDataSqlite`.
- `BulkCopyAsync` for PostgreSQL moved to `Zenze.Orm.PostgreSql.Npgsql`.

### Added

- `BulkInsertUnnestAsync` for PostgreSQL: one INSERT with an array for each column, without the limit of 65,535 parameters.

### Fixed

- `BulkCopyAsync` writes in the schema of the map, and accepts columns with a cast (enumerations, `jsonb`).

## 0.8.2 - 2026-12-15

- Documentation divided in pages, in English and Italian, and the logo. No changes to the code.

## 0.8.1 - 2026-12-10

- Updated dependencies: the latest 10.x of Microsoft.Extensions, Microsoft.Data.Sqlite and Npgsql, and the libraries of the `zenze` tool.

## 0.8.0 - 2026-12-09

### Upgrading

- The methods of the session that run SQL text take `CommandOptions` instead of the parameters alone, and the batches `BatchOptions`. A `Dictionary<string, object?>` still works, because it converts by itself; a variable declared as `IReadOnlyDictionary` must be passed as `new CommandOptions(parameters)`. A class of yours that implements `IDbSession` must follow the new signatures.
- The updates and deletes of the crudder no longer take a modifier: use `UpdateIgnoreAsync`, `DeleteIgnoreAsync` and the others of `Zenze.Orm.MySql` and `Zenze.Orm.Sqlite`.

### Added

- Prepared commands, chosen for the session (`PrepareCommands`), for a query or for a crudder (`SetPrepared`).
- `ExistsAsync` of the crudder without conditions.
- `SqlExpression.Int`, to write a whole number in the query instead of a parameter.

## 0.7.0 - 2026-12-07

### Upgrading

- **Generate the code again** with `zenze scaffold`: the methods that read the related rows use the new `TableMapFactory.Create`.
- `CountWhereAsync()` and `CountDistinctWhereAsync()` without conditions become `CountAsync()` and `CountDistinctAsync()`.
- `CrudderFactory` has one constructor, `(session, tableMapFactory, hooks)`: the default schema and its resolver go to the `TableMapFactory`. `CreateTableMap` and `Schema` are gone: use `crudders.TableMapFactory`.
- `TableMapFactory.CreateRelated` becomes `Create(alias, relatedTable)`.
- `IStatementModifier` and `SetModifier` become `IQueryModifier` and `AddModifier`; `MySqlIgnore` and `SqliteIgnore` become `IgnoreModifier`.

### Added

- `Ignore()` on an INSERT on every database, and on UPDATE and DELETE where the database has it (MySQL and MariaDB; UPDATE only on SQLite).

## 0.6.0 - 2026-12-06

### Added

- `SqlExpression.Year`, `Month`, `Day`, `Hour`, `Minute` and `Second`, written as each database has them.
- `SqlExpression.Cast` with a portable type (`SqlDataType.Text`, `Integer`, `Decimal`, `Date`, `DateTime`).
- `QuerySession.Provider`, to run different code on different databases.

## 0.5.0 - 2026-12-02

### Upgrading

- The index hints moved to `Zenze.Providers.MySql`, and the UPDATE and DELETE that skip the refused rows to the packages of MySQL and SQLite.

### Added

- `CrudderBatch`, to read the rows of more selects in one round trip.
- The methods that read the related rows take `where`, `orderBy` and `limit`, and can read those of many entities together.
- `Zenze.Orm.MySql`, `Zenze.Orm.PostgreSql` (with `BulkCopyAsync`) and `Zenze.Orm.Sqlite`, with what only one database can do.
- `BulkWriteAsync`, to write your own bulk load for a crudder.

## 0.4.0 - 2026-12-01

### Upgrading

- **Generate the code again** with `zenze scaffold`: the generated entities derive from `EntityBase<T>`, and the maps and the crudders have new signatures.
- `ICreatableTableMap<T>` becomes `ITableMap<T>`, and `TableMapFactory` is an object to create or inject, no longer a static class.
- The `ColumnMap` without a type and `AsUntyped()` are gone: use `ColumnMap<T>`.

### Added

- Generated methods that read the related rows through the foreign keys (`GetRelated...By...Async`), also through relations declared by you.
- `Clone` and `CopyTo` on the entities.
- The schema of each table chosen at runtime, for applications with more tenants, and aliases of the schemas in the generated code.

## 0.3.1 - 2026-11-30

The first public version: the database session, the query builder, the micro-ORM with the code generated by the `zenze` tool and the migrations, for MySQL, MariaDB, PostgreSQL and SQLite.
