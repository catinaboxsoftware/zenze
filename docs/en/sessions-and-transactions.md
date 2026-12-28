# Sessions and transactions

**English** · [Italiano](../it/sessions-and-transactions.md)

[← Zenze](../../README.md) · [Documentation](README.md)

## The session

A `QuerySession` (a `DbSession` with a dialect) is one unit of work: one connection, opened from the data source at the first command and kept until the session is disposed, and at most one transaction. In an application it lives for one scope (e.g. one HTTP request) and is disposed with it: a transaction left open is rolled back and the connection goes back to the pool. Do not keep it in a singleton or share it between threads.

```csharp
// outside dependency injection: a session on a data source, disposed when the work is done
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using QuerySession session = new(dataSource, MySqlDialect.Instance);
```

A session can also work on a connection and a transaction of the caller (`new DbSession(connection, transaction)`), e.g. inside code that already has them: it then never opens, commits or rolls back transactions. With a connection and no transaction (`new DbSession(connection)`) it opens its own transactions on that connection, as it does on its own connection.

## How a crudder knows its connection

A crudder does not choose a connection: it uses the session of the factory that created it, and all the crudders of a factory share its session, so one connection and one transaction.

```
data source (one for each connection string, for the whole application)   the pool of connections towards a server
  └─ QuerySession (one for each connection string, in each scope)         one connection, taken at the first query, and the transaction
       └─ CrudderFactory (one for each registration, in each scope)       the session plus a default schema
            └─ OrderCrudder                                               uses the session of the factory for every query
```

A `CrudderFactory` takes the `TableMapFactory` that gives the default schema (`new CrudderFactory(session, new TableMapFactory(session, "tenant"))`): the crudders and maps it creates without a schema take it (`crudders.Create<OrderCrudder>("o")`); `Create<T>(alias, schema)` and `TableMapFactory.Create<T>(alias, schema)` choose another one, also `null` for the database of the connection.

## Transactions

`RunInTransactionAsync` runs an action in a transaction: it opens one, commits it when the action ends and rolls it back if the action throws. When the session is already in a transaction the action joins it, and commit and rollback are left to whoever opened it, so methods that write can call each other without knowing who started the transaction.

```csharp
// a service of the application: the session and the CrudderFactory of the request come from dependency injection
public sealed class OrderService(QuerySession session, CrudderFactory crudders)
{
    // writes the order and its rows together, or nothing if one write fails
    public async Task PlaceAsync(Order order, List<OrderItem> orderItems)
    {
        await session.RunInTransactionAsync(async ct =>
        {
            await crudders.Create<OrderCrudder>().InsertAsync(order, ct);
            await crudders.Create<OrderItemCrudder>().InsertManyAsync(orderItems, ct);
        });
    }
}
```

An optional handler receives the exception of the action, or of an action run before the commit, after the rollback and chooses whether to rethrow it; an error of the commit, or of an action run after it, is not given to the handler, since nothing was rolled back. `BeginTransactionAsync`, `CommitTransactionAsync` and `RollbackTransactionAsync` are there when the transaction must be driven by hand.

A crudder opens a transaction by itself only when it needs one: the insert that reads back the row with `LAST_INSERT_ID()` on MySQL, the writes with hooks, `InsertManyAsync`, `UpdateManyAsync` and `BulkInsertAsync`. Inside your transaction it joins it.

### Isolation level

Without a level a transaction has the one the driver chooses: repeatable read on MySQL and MariaDB, read committed on PostgreSQL and SQL Server, serializable on SQLite. `RunInTransactionAsync` and `BeginTransactionAsync` take another one in their `TransactionOptions`, as an `IsolationLevel` of `System.Data`. With read committed every read sees what the others committed until then; with repeatable read the transaction keeps seeing the rows as they were when it first read them.

```csharp
public sealed class OrderShipping(QuerySession session)
{
    // leaves out the orders not paid without a lock, then locks the order and checks everything again: other sessions may have changed it while this one waited
    public async Task<bool> ShipAsync(long orderId)
    {
        bool isShipped = false;
        await session.RunInTransactionAsync(async ct =>
        {
            SelectQuery statusQuery = new SelectQuery()
                .Select("status")
                .From("orders")
                .Where(new PredicateCollection().AddComparison("id", orderId));
            if (await session.GetScalarAsync<string>(statusQuery, ct) != "paid") return;
            SelectQuery lockQuery = statusQuery
                .Clone()
                .ForUpdate();
            string? status = await session.GetScalarAsync<string>(lockQuery, ct);
            SelectQuery missingQuery = new SelectQuery()
                .SelectCount()
                .From("order_items")
                .Where(new PredicateCollection()
                    .AddComparison("order_id", orderId)
                    .AddComparison("is_ready", false));
            if (status != "paid" || await session.GetScalarAsync<int>(missingQuery, ct) > 0) return;
            UpdateQuery shipQuery = new UpdateQuery()
                .Update("orders")
                .Set("status", "shipped")
                .Where(new PredicateCollection().AddComparison("id", orderId));
            isShipped = await session.ExecuteAsync(shipQuery, ct) == 1;
        }, new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted });
        return isShipped;
    }
}
```

On MySQL and MariaDB, without the level, the last check would count the rows as they were at the first read, before the wait.

An action with a level joins the open transaction only when it has the same level. With another level, or when the transaction was opened without one, `RunInTransactionAsync` throws an `InvalidOperationException` before the action runs, because the level of an open transaction cannot change: ask for it where the transaction begins. An action without a level joins any transaction, and so do the writes of a crudder. Of a transaction opened by the caller or by another library, the session knows the level its driver tells: read committed on PostgreSQL and SQL Server when it was opened without one, and serializable on SQLite also when read committed or repeatable read was asked.

The level goes to the driver, which refuses the ones it does not know and adapts some of them:

- **SQLite**: read committed and repeatable read become serializable, `ReadUncommitted` reads the data not committed yet only with a shared cache (`Cache=Shared`), and `Snapshot` is refused.
- **PostgreSQL**: `ReadUncommitted` works as read committed, `Snapshot` as repeatable read.
- **MySQL and MariaDB**: `Snapshot` is a repeatable read that sees the data as it was when the transaction began.
- **SQL Server**: `Snapshot` must be enabled on the database (`ALLOW_SNAPSHOT_ISOLATION`).

The next transaction never keeps the level of the one before, but the commands that run outside a transaction can:

- **SQL Server** keeps the level on the connection until its next transaction, also when the connection goes back to the pool and another session takes it. After a transaction with `ReadUncommitted`, the plain reads of another request can see data not committed yet. `ReadCommitted` has no effect, since it is the default. For the other levels, use a data source with its own connection string (e.g. another `Application Name`), which has its own pool, and run all its commands in a transaction.
- **MySQL and MariaDB** keep it only until the next transaction or the end of the session, with `ConnectionReset=true`, the default of MySqlConnector.

On a connection of the caller without a transaction the session begins its own, with the level asked. An `IExternalTransactionManager` receives the options in `BeginAsync(options)`, and begins the transaction of its library with their level.

## Waiting for a lock

By default a transaction that finds a row locked by another one waits as long as the server says (50 seconds on MySQL and MariaDB, forever on PostgreSQL and SQL Server). `TransactionOptions.LockWaitTimeoutMs` sets how long it waits, in milliseconds, for the transactions that the session opens: after that time the database raises its own error (1205 on MySQL and MariaDB, `55P03` on PostgreSQL, 1222 on SQL Server).

```csharp
// a session on a data source, and a transaction that gives up after 5 seconds on a locked row
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using QuerySession session = new(dataSource, MySqlDialect.Instance);
await session.RunInTransactionAsync(async ct =>
{
    await session.ExecuteAsync("UPDATE orders SET status = 'shipped' WHERE id = 1", cancellationToken: ct);
}, new TransactionOptions { LockWaitTimeoutMs = 5000 });
```

- The value goes from 1 to `Int32.MaxValue`, or `TransactionOptions.INFINITE_LOCK_WAIT` to wait without a limit. Zero is refused, since the databases give it opposite meanings (no limit on PostgreSQL, no wait on SQL Server).
- The wait is per lock, not per transaction: a transaction that waits for several locks can take longer.
- MySQL and MariaDB count in whole seconds, so the value is rounded up (1500 becomes 2 seconds).
- The wait is put back to the one of the server when the transaction ends, also when it fails, and the connection goes back to the pool without it. On PostgreSQL it ends with the transaction by itself. On MySQL, MariaDB and SQL Server it goes back to the default of the server, so a wait you had set by hand on a connection of yours is lost; the actions run after the commit still have the wait of the transaction.
- SQLite has no wait for a lock: with the option `NotSupportedException` is thrown before the transaction begins.
- It works through `QuerySession`, which knows the database; a plain `DbSession` refuses it.
- It applies to the transactions the session opens: on its own connection, on a connection of the caller without a transaction, or through an `IExternalTransactionManager`. An action with a wait joins an open transaction only if the session began it with the same wait; otherwise `InvalidOperationException` is thrown before the action runs, because the wait of an open transaction cannot change: ask for it where the transaction begins.

Two cases are worth knowing, in a transaction that is not the one the session began: a handler passed to `RunInTransactionAsync` that absorbs the error of an action leaves in the transaction what the action had already written, since nothing is rolled back; and the error of a hook leaves the write in the transaction of the caller, which must be rolled back by whoever opened it.

## Before the commit

`BeforeCommitAsync` runs an action inside the transaction, just before its commit: the work that must be part of the same commit but can be done only when the writes are over, such as rows collected along the way and written together, or a check that refuses the whole commit.

```csharp
public sealed class StockService(QuerySession session)
{
    // takes goods from the stock: the check runs at the commit of the transaction of the caller, when all the goods have been taken
    public async Task TakeAsync(long productId, int quantity)
    {
        UpdateQuery takeQuery = new UpdateQuery()
            .Update("stock")
            .Set("quantity", SqlExpression.Add(SqlExpression.Column("quantity"), SqlExpression.Value(-quantity)))
            .Where(new PredicateCollection().AddComparison("product_id", productId));
        await session.ExecuteAsync(takeQuery);
        await session.BeforeCommitAsync(async ct =>
        {
            SelectQuery negativeQuery = new SelectQuery()
                .SelectCount()
                .From("stock")
                .Where(new PredicateCollection().AddComparison("quantity", 0, Operator.LessThan));
            if (await session.GetScalarAsync<int>(negativeQuery, ct) > 0) throw new InvalidOperationException("The stock cannot go below zero");
        });
    }
}
```

The actions run in order when the transaction opened by the session is committed, also the ones added while they run (e.g. by the hooks of the crudders they use), until none is left. They see the writes of the transaction, and what they write is committed with it. When one throws, the others do not run, nothing is committed and the actions after the commit are dropped: `RunInTransactionAsync` rolls the transaction back and gives the error to its handler, while after `CommitTransactionAsync` the transaction stays open and can only be rolled back. An action cannot begin, commit or roll back the transaction itself. A rollback drops the actions too, and without a transaction an action runs at once. In a transaction of the caller of an external connection `BeforeCommitAsync` throws, because the commit is the caller's.

## After the commit

`AfterCommitAsync` runs an action once the data written so far is committed: the work that must not see data that may still be rolled back, such as a message to another system, a cache to clear or a log written elsewhere.

```csharp
// IOrderMailer: a service of your application that sends e-mails
public sealed class CheckoutService(QuerySession session, CrudderFactory crudders, IOrderMailer mailer)
{
    public async Task ConfirmAsync(Order order)
    {
        await session.RunInTransactionAsync(async ct =>
        {
            await crudders.Create<OrderCrudder>().InsertAsync(order, ct);
            // the e-mail is sent only if the order is committed
            await session.AfterCommitAsync(_ => mailer.SendConfirmationAsync(order.Id), ct);
        });
    }
}
```

In a transaction the action waits for its commit, also of an outer transaction joined by `RunInTransactionAsync`, and a rollback drops it; without a transaction it runs at once. The actions run in order, all of them even when one fails, and the error of a failed action is thrown by the commit, whose data stays committed.

## After the rollback

`AfterRollbackAsync` runs an action after the transaction is rolled back: the work that the database cannot undo, such as a file already written to disk, or state collected in memory for the commit (the hook of [one entry for each transaction](hooks.md#one-entry-for-each-transaction)).

```csharp
// IFileStore: a service of your application that stores files
public sealed class AttachmentService(QuerySession session, IFileStore files)
{
    // stores the file before the row that points to it, and deletes it if the transaction is rolled back
    public async Task AddAsync(long orderId, string fileName, byte[] content)
    {
        await session.RunInTransactionAsync(async ct =>
        {
            string path = await files.SaveAsync(fileName, content, ct);
            await session.AfterRollbackAsync(token => files.DeleteAsync(path, token), ct);
            InsertQuery attachmentQuery = new InsertQuery()
                .Into("attachments")
                .Values(("order_id", orderId), ("path", path));
            await session.ExecuteAsync(attachmentQuery, ct);
        });
    }
}
```

The actions run in order after `RollbackTransactionAsync`, after the rollback of `RunInTransactionAsync` when its action throws, and when the connection breaks during the transaction. All of them run even when one fails: the rollback throws their errors, while `RunInTransactionAsync` ignores them, to keep the error that caused the rollback. A commit drops them, also a commit that fails, even when the database refused it: the session cannot always tell whether the data was committed, and undoing the work of committed data would do more harm than leaving something behind. A session disposed with its transaction still open drops them too. An action after the rollback cannot begin a transaction, also implicitly: `RunInTransactionAsync`, `InsertManyAsync` and the writes of a crudder with hooks are refused, and `RunInTransactionAsync` ignores that error too. Without a transaction there is nothing to roll back, and the action never runs.

## Decorators

A decorator wraps a session to add a behaviour, such as a log of the SQL or the retry of transient errors. It derives from `DbSessionDecoratorBase`, which passes every call to the wrapped session, and overrides only what it changes: the members added to `IDbSession` in later versions reach the wrapped session without changing it. `BeginTransactionAsync` and `RunInTransactionAsync` without options call the overloads with `TransactionOptions`, so a decorator of the transactions overrides only those, and sees also the transactions of the crudders.

```csharp
// logs the SQL run as text and how long it took, and leaves the rest to the wrapped session
public sealed class LoggingSession(IDbSession session, ILogger<LoggingSession> logger) : DbSessionDecoratorBase(session)
{
    public override async Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        long started = Stopwatch.GetTimestamp();
        int rows = await base.ExecuteAsync(sql, options, cancellationToken);
        logger.LogInformation("{Sql}: {Rows} rows in {Elapsed}", sql, rows, Stopwatch.GetElapsedTime(started));
        return rows;
    }
}
```

A query session uses it as any other: `new QuerySession(new LoggingSession(new DbSession(dataSource), logger), MySqlDialect.Instance)`.

## Batches

`InsertManyAsync` sends its inserts in batches of commands (`DbBatch`), one round trip for each 500 entities, when the driver supports them (`session.CanBatch`); `session.GetBatchReaderAsync(queries)` sends your own commands the same way and reads their results in order.

To read the rows of more crudders in one round trip, create the selects with `crudder.CreateSelectQuery(where, distinct, limit, offset, orderBy)` (the select `SelectWhereAsync` runs), add them to `crudders.CreateBatch()` with `batch.Add(crudder, select)` and call `await batch.ExecuteAsync()`: each `Add` returns a `BatchRows<TEntity>` whose `Rows` are the entities of that select. Where the driver cannot batch, the selects run one after the other. A batch is used once.

A batch needs no `ILookup` or loops, only the selects:

```csharp
public sealed class DashboardQueries(CrudderFactory crudders)
{
    // reads the users and the sessions in one round trip: each select is created by its crudder and added to the batch
    public async Task<(IReadOnlyList<User> Users, IReadOnlyList<Session> Sessions)> GetAsync()
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        SessionCrudder sessions = crudders.Create<SessionCrudder>();
        CrudderBatch batch = crudders.CreateBatch();
        BatchRows<User> userRows = batch.Add(users, users.CreateSelectQuery(limit: 50));
        BatchRows<Session> sessionRows = batch.Add(sessions, sessions.CreateSelectQuery(limit: 50));
        await batch.ExecuteAsync();
        return (userRows.Rows, sessionRows.Rows);
    }
}
```

## Prepared commands

A session runs its commands as text by default. `session.PrepareCommands = true` prepares every command on the server before running it. A query of the query builder chooses for itself with `SetPrepared(true)` or `SetPrepared(false)`, and gives it back to the session with `SetPrepared(null)` (read with `GetPrepared()`, null when it leaves the choice to the session), and a call with SQL text with its `CommandOptions` (`session.ExecuteAsync(sql, new CommandOptions { Parameters = parameters, Prepare = true })`): the choice holds only for that run and changes how the query runs, not its SQL text. The options carry the parameters too, and a `Dictionary<string, object?>` converts to options by itself, so `session.ExecuteAsync(sql, parameters)` stays as it is. The driver deduces the type of a parameter from its .NET value; to choose it, give the value with its type, `new DbParameterValue("a@x.it", DbType.AnsiString) { Size = 100 }`, wherever a value is accepted, also in the conditions of the query builder. A batch is one command for the driver: it chooses with its own `BatchOptions` (`session.GetBatchReaderAsync(queries, new BatchOptions { Prepare = true })`), and the choices of its queries do not count. A crudder chooses for every query it builds with `crudder.SetPrepared(true)` (`GetPrepared()`, `SetPrepared(null)` to give the choice back to the session), its own batches included (the insert or update with the reading back of the row); a query passed to `SelectQueryAsync` keeps its own choice when it has one, while a `CrudderBatch` and the writer of `BulkWriteAsync` follow the session.

Preparing costs one more round trip, and pays back only for a query run many times on the same connection. MySqlConnector closes the prepared statements when it resets a connection taken from the pool (`ConnectionReset=true`, its default), so with MySQL and MariaDB they last as long as the session; Npgsql keeps them across the pool.

```csharp
public sealed class ImportQueries(QuerySession session)
{
    // runs the same lookup for every code of an import, prepared once on the connection of the session
    public async Task<List<long>> GetIdsAsync(IReadOnlyList<string> codes)
    {
        List<long> ids = [];
        foreach (string code in codes)
        {
            SelectQuery idQuery = new SelectQuery()
                .Select("id")
                .From("products")
                .Where(new PredicateCollection().AddComparison("code", code))
                .SetPrepared(true);
            ids.Add(await session.GetScalarAsync<long>(idQuery));
        }
        return ids;
    }
}
```
