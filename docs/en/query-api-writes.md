# The query API: INSERT, UPDATE, DELETE and locks

**English** · [Italiano](../it/query-api-writes.md)

[← Zenze](../../README.md) · [Documentation](README.md)

## INSERT, UPDATE, DELETE

```csharp
UserTableMap u = new("u");
OrderTableMap o = new("o");

// two rows; the columns of the second row can be in any order
InsertQuery usersQuery = new InsertQuery()
    .Into(u)
    .Value(u.Id, 1)
    .Value(u.Email, "a@x.it")
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp())
    .NextRow()
    .Value(u.Email, "b@x.it")
    .Value(u.Id, 2)
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp());

// one row for each item of a list
List<Order> newOrders = [new() { Id = 10, Total = 20m }, new() { Id = 11, Total = 35m }];

InsertQuery ordersQuery = new InsertQuery()
    .Into(o)
    .Rows(newOrders, (row, order) => row.Value(o.Id, order.Id).Value(o.Total, order.Total));

// the rows of a query: INSERT INTO archive (id, email) SELECT ...
SelectQuery oldUsersQuery = new SelectQuery()
    .Select("id", "email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("created_at", new DateTime(2020, 1, 1), Operator.LessThan));

InsertQuery archiveQuery = new InsertQuery()
    .Into("archive")
    .Select(oldUsersQuery, "id", "email");

// the same email already exists: update its creation date (upsert), or keep the row as it is
InsertQuery upsertQuery = new InsertQuery()
    .Into(u)
    .Value(u.Email, "a@x.it")
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp())
    .OnConflictUpdate([u.Email], u.CreatedAt);

InsertQuery ignoreQuery = new InsertQuery()
    .Into(u)
    .Value(u.Email, "a@x.it")
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp())
    .OnConflictIgnore(u.Email);

// skip the rows the database refuses, as the database does it: INSERT IGNORE (MySQL, MariaDB), INSERT OR IGNORE (SQLite), ON CONFLICT DO NOTHING (PostgreSQL); refused on SQL Server
InsertQuery skipQuery = new InsertQuery()
    .Into("users")
    .Values(("id", 1), ("email", "a@x.it"))
    .Ignore();

// the columns of the inserted row, read back (PostgreSQL, MariaDB, SQLite, SQL Server)
InsertQuery returningQuery = new InsertQuery()
    .Into("users")
    .Values(("email", "c@x.it"))
    .Returning("id");

// UPDATE and DELETE with their conditions
UpdateQuery payQuery = new UpdateQuery()
    .Update("orders")
    .Set("status", "paid")
    .Set("updated_at", SqlExpression.CurrentTimestamp())
    .Where(new PredicateCollection().AddComparison("id", 10));

DeleteQuery cleanupQuery = new DeleteQuery()
    .From("sessions")
    .Where(new PredicateCollection().AddComparison("active", false));
```

Each value of an INSERT goes with its column: `Value(column, value)` for a column of a generated map, which accepts only a value of its type, or `Values(("name", value), ...)` for columns by name. The first row sets the columns; `NextRow()` starts another row, which must have the same columns, in any order: a row with a column more or less is refused when the query is built. `Rows(items, (row, item) => row.Value(...))` adds one row for each item of a sequence, after the rows added before (`Rows(items, item => [("name", value), ...])` with columns by name); the sequence is read when the query is built, and a `Value` or `Values` after it starts a new row. In an UPDATE, `Set(column, value)` checks the type the same way. `INSERT ... SELECT` names its columns in `Select(query, columns)`.

An UPDATE or DELETE without conditions is refused unless you call `WithoutWhere()`. On MySQL and MariaDB they can join other tables and use `OrderBy` and `Limit`; on SQL Server they can join other tables and use `Limit` alone.

The upsert is written by the dialect: `ON DUPLICATE KEY UPDATE c = new.c` (MySQL 8.0.19+), `ON DUPLICATE KEY UPDATE c = VALUES(c)` (MariaDB), `ON CONFLICT (key) DO UPDATE SET c = EXCLUDED.c` (PostgreSQL and SQLite; on SQLite an `INSERT ... SELECT` with a conflict clause reads the query as a subquery, `SELECT * FROM (...) WHERE TRUE`, since SQLite would read the `ON` of `ON CONFLICT` as a join condition), `MERGE ... WITH (HOLDLOCK)` (SQL Server, which needs the columns of the key and refuses the same key twice in one statement). `OnConflictIgnore()` skips only the unique key conflicts on every database (on SQL Server with the columns of the key); `Ignore()` uses the native form of the database, with its meaning (see the `Ignore` variants of the crudder), and on UPDATE is written as `UPDATE IGNORE` (MySQL, MariaDB) or `UPDATE OR IGNORE` (SQLite), refused on PostgreSQL and SQL Server. `OnConflictUpdate([key], columns)` takes first the columns of the unique key, in brackets because they can be more than one, then the columns to update; the others stay as they are in the existing row. Both accept columns of a generated map or, by name, `OnConflictUpdate(["email"], "created_at")`.

## Locks, hints and tags

```csharp
// the orders to work on, locked until the end of the transaction
SelectQuery query = new SelectQuery()
    .Select("o.id")
    .From("orders", "o")
    .InnerJoin(("users", "u"), "id", "o.user_id")
    .Where(new PredicateCollection().AddComparison("o.status", "new"));
query.ForUpdate(LockWait.SkipLocked);                                                     // FOR UPDATE SKIP LOCKED; also ForUpdate(), ForShare(LockWait.NoWait)
query.AddHint(OptimizerHint.MaxExecutionTime(1000), OptimizerHint.JoinOrder("o", "u"));   // MySQL optimizer hints (Zenze.Providers.MySql)
query.AddTag("ReportService.MonthlyTotals");                                              // /* ReportService.MonthlyTotals */ SELECT ...
```

MySQL and MariaDB also have named locks on the session: `await using MySqlNamedLock? held = await session.AcquireLockAsync("import", TimeSpan.FromSeconds(5));`, or `await session.RunLockedAsync("import", TimeSpan.FromSeconds(5), RunImportAsync)` to run a piece of work holding the lock (it returns false if the wait expires). A name longer than 64 characters, the limit of MySQL, is replaced by its SHA-256.

What each database accepts: see [Databases and dialects](databases-and-dialects.md#databases-and-dialects).
