# Changelog

What changes in each version of Zenze, for those who use it. While the version is 0.x the API can still change: what needs attention when you upgrade is under **Upgrading**.

## 0.16.0

### Upgrading

- **A join on two typed columns requires the same .NET type**, also when one of them is nullable: `InnerJoin(u, u.Email, o.UserId)`, an `int` with a `long` and two different enumerations no longer compile. A column by name or an expression without a type still joins any column. To compare different types on purpose, pass the condition: `InnerJoin(u, new PredicateCollection().AddRelation(u.Id, o.UserId))`. The same holds for `LeftJoin`, `RightJoin`, `FullJoin` and `Join`, with a table or a subquery.
- **A join on two columns needs both sides with the same .NET type, or at least one side given as a name or an expression without a type** (`IUntypedExpression`). An operand whose static type is `ISqlExpression` or `ColumnMapBase` therefore joins only a name or an expression without a type; otherwise use `AddRelation`. Your own `ISqlExpression` implementations can implement `IUntypedExpression`.
- A join of a `string` column with a `string?` one gets the compiler's nullability warning CS8620, as `EqualTo` on the same columns already does.
- Compile your code again: the signatures of these methods have changed.
- **The namespace `Zenze.Queries` is split in four**, one for each folder: `Zenze.Queries.Statements` (`Query`, `SelectQuery`, `InsertQuery`, `UpdateQuery`, `DeleteQuery`, `IQuery`), `Zenze.Queries.Clauses` (`JoinType`, `SortDirection`, `SetOperation`), `Zenze.Queries.Modifiers` (`LockMode`, `LockWait`, `OptimizerHint`, `ITableHint`) and `Zenze.Queries.Sessions` (`QuerySession`, `ZenzeSessions`, the registration of the services). Change your `using` directives, and run the scaffold again: the generated code imports the new namespaces.
- **The index hints of MySQL and MariaDB are in `Zenze.Providers.MySql.Indexes`** (`IndexHint` and the other types of the hints): add that `using`.
- **The constant `TransactionOptions.InfiniteLockWait` is now `TransactionOptions.INFINITE_LOCK_WAIT`.** Its value does not change.
- **The abstract class of the mapped columns, `ColumnMap`, is now `ColumnMapBase`**; `ColumnMap<T>` does not change. Run the scaffold again, since the generated code names the class.
- **`SqlDialectBase.ConvertParameterValue` is now `ToParameterValue`**: rename the override in a dialect of your own.
- **In `MigrationStoreBase`, `RecordAsync` is now `AddRecordAsync` and `UseSchemaAsync` is now `SetSchemaAsync`**: change the calls, and the override in a store of your own.
- **In `Zenze.Scaffolding`, three methods have new names**: `SchemaAliasMapping.Validate` is now `Check`, `GeneratedFileWriter.CompareAsync` is now `GetDifferencesAsync` and `GeneratedFileWriter.WriteAsync` is now `SaveAsync`. The command line tool does not change.
- **The classes of the extension methods are named after the type they extend**, with the database in front in the packages of a database: `IDbSessionExtensions` (was `DbSessionMappingExtensions` and `DbSessionStreamingExtensions`), `QuerySessionExtensions`, `ITypedExpressionExtensions`, `IUntypedExpressionExtensions` and `ISqlExpressionExtensions` (were `ExpressionConditions`, `ExpressionAliases` and `ExpressionTypes`), `TableMapBaseExtensions` (the properties that were in `TableMapNames`), `IServiceCollectionExtensions`, `IHostApplicationBuilderExtensions`, `IHostExtensions`, `IServiceProviderExtensions`, and for a database `...CrudderBaseExtensions`, `...IHostApplicationBuilderExtensions`, `...MigrationOptionsExtensions`, `MySqlSqlExpressionExtensions`, `SqlServerSqlExpressionExtensions`, `MySqlIDbSessionExtensions`, `MySqlOptimizerHintExtensions`, `MySqlUpdateQueryExtensions`, `MySqlDeleteQueryExtensions` and `SqliteUpdateQueryExtensions`. Calls written as extension methods do not change; change the code that names a class, and compile again.
- **`STRING_AGG` of SQL Server is now written `SqlExpression.StringAgg(...)`**, like the functions of the other databases, instead of `SqlServerExpressions.StringAgg(...)`.

### Fixed

- A table named like a type of `Zenze.Queries.Predicates` (e.g. `operator`) now gets the entity suffix: with relationships, its generated code did not compile. The suffix applies also without relationships: a table that compiled before is renamed when you run the scaffold again, so update the code that names it.

## 0.15.0 - 2026-12-23

### Upgrading

- **The enum `PredicateType` is no longer public**: no public member took or returned it.
- **With hooks, `UpdateManyAsync` runs those of a batch after it**, no longer after each row: a hook sees the rows of the whole batch already updated, and what it changes on an entity of the same batch is not written by that call. The hooks still run once for each row written, in the order of the entities, with the old values.

### Added

- **Fewer round trips for many updates.** `UpdateManyAsync` sends its UPDATEs, still one per row and only for the changed columns, in one batch for every 500 entities where the driver supports batches. Where the database changes columns by itself, the rows are read back in the same batch. With a concurrency column, triggers or an Ignore variant the statements are still sent one at a time, as on SQLite.

## 0.14.0 - 2026-12-21

### Upgrading

- **`ITableMap` is gone: a table map derives from `TableMapBase`**, which describes the table with methods. `GetName()`, `GetSchema()`, `GetAlias()`, `GetColumns()`, `GetPrimaryKey()` and `GetHasTriggers()` replace the properties `Name`, `Schema`, `Alias`, `Columns`, `PrimaryKey` and `HasTriggers`, which you reached only through a cast to `ITableMap`. A generated map has a property for each column, so a method does not take a name a column needs, and the cast is no longer necessary.
- **Where you wrote `ITableMap`, write `TableMapBase`**: in your signatures, and in the constraints, which become `where TTableMap : TableMapBase, ITableMap<TTableMap>`. `ITableMap<TSelf>` stays, with the static members that create a map from its type.
- **The generated maps override `BuildColumns` and `BuildPrimaryKey`**, no longer `GetColumns` and `GetPrimaryKey`, which are now the public methods: generate the code again with `zenze scaffold`. A column whose name would be one of these methods gets the `Column` suffix (`get_name` becomes `GetNameColumn`).
- A table map written by hand derives from `TableMapBase` and overrides the two `Build` methods.
- `GetFullTableName`, which was on `ITableMap`, is no longer public: the queries write the name of a table by themselves.
- **`new DbSession(connection)` opens its own transactions**: on a connection of the caller without a transaction, `RunInTransactionAsync` and `BeginTransactionAsync` now begin one (with the isolation level asked), where before the session ran the action without a transaction and refused a level. Pass a transaction, `new DbSession(connection, transaction)`, to keep the old behaviour of joining the one of the caller.
- `CrudderBase.Hooks` lists only the hooks interested in the entities of the crudder (see `AppliesTo` below): a class of yours that reads it sees the same list if your hooks do not define `AppliesTo`.

### Added

- **`ICrudderHook.AppliesTo(Type entityType)`**, by default true, so that a hook says which entities it is interested in. A crudder keeps only those hooks when it is created, and one left with none writes as if there were no hooks: no transaction of its own, no state kept to put back, no columns worked out. The hooks you have written are not changed. See [Hooks](docs/en/hooks.md).
- **`TransactionOptions.LockWaitTimeoutMs`** sets how long a transaction waits for a lock, in milliseconds, with `TransactionOptions.InfiniteLockWait` for no limit; it goes through `QuerySession`, on MySQL, MariaDB, PostgreSQL and SQL Server, and is put back when the transaction ends. See [Sessions and transactions](docs/en/sessions-and-transactions.md).
- **`new DbSession(connection)`** without a transaction, for a connection of the caller on which the session begins its own.
- **Fewer round trips for many rows.** `InsertManyAsync` sends the rows of a batch in multi-row `INSERT`s when every column is written, so that nothing is read back. `DeleteManyAsync` sends its DELETEs, still one per row and in the order of the entities, in one batch for every 500 entities where the driver supports batches, so foreign keys, counts, privileges and text keys behave as before; with hooks, those of a batch run after it, and only for the rows deleted. MySqlConnector does not count the rows of each command of a batch, so there each DELETE is followed by `SELECT ROW_COUNT()` (`SqlDialectBase.GetAffectedRowsSql`). With a concurrency column, triggers or an Ignore variant the statements are still sent one at a time, as on SQLite.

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
