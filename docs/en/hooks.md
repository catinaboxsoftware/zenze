# Hooks

**English** · [Italiano](../it/hooks.md)

[← Zenze](../../README.md) · [Documentation](README.md)

A hook is code that runs after every write a crudder makes on the row of an entity, in the same transaction: if it throws, the write is rolled back (on a session over an external connection, only inside the caller's transaction). It is the place for an activity log, an outbox or a check that needs the database.

```csharp
// Program.cs: the hooks registered are given to every CrudderFactory
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<ICrudderHook, ActivityLogHook>();

// a hook that writes a row of the activity log for every write of an entity, in the same transaction
public sealed class ActivityLogHook : ICrudderHook
{
    public async Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken)
    {
        string columns = string.Join(", ", change.Changes.Select(column => $"{column.Column.Name}: {column.OldValue} -> {column.NewValue}"));

        InsertQuery logQuery = Query
            .InsertInto("activity_log")
            .Values(("table_name", change.Table.Name), ("action", change.Action.ToString()), ("row_key", string.Join(",", change.PrimaryKey)), ("changes", columns));
        await session.ExecuteAsync(logQuery, cancellationToken);
    }
}
```

- **What it receives.** `change.Action` (insert, update, delete, or upsert, which does not say which of the first two), `change.Table`, `change.Entity` (with the values read back, e.g. the generated key), `change.PrimaryKey` and `change.Changes`: the columns written with their old and new value. An insert and an upsert give the columns written, an update the changed columns, a delete none. The old values come from the change tracking of the entity, so they are known only for an entity read from or already written to the database.
- **When it runs.** After `InsertAsync`, `InsertManyAsync` (once for each entity), `UpsertAsync`, `UpdateAsync`, `UpdateManyAsync`, their `Ignore` variants, `DeleteAsync` and `DeleteManyAsync` (once for each entity) and their `Ignore` variants, only when a row was written. The session given to the hook is the one of the crudder, so what the hook writes is in the same transaction.
- **Work outside the database.** A hook runs before the commit: what must happen only once the write is committed (a message, a cache) goes in `session.AfterCommitAsync(...)` from the hook; what must be written once for the whole transaction, in `session.BeforeCommitAsync(...)`.
- **When it does not run.** Writes without entities: `BulkInsertAsync`, `BulkInsertIgnoreAsync`, `BulkInsertUnnestAsync`, `BulkCopyAsync`, `BulkUpsertAsync`, `DeleteWhereAsync`, `DeleteAllAsync()`, queries written by hand; rows skipped by an `Ignore` variant or modifier.
- **Registration.** Every `ICrudderHook` registered in dependency injection is given to the `CrudderFactory` of every registration, in registration order; outside dependency injection pass them to `new CrudderFactory(session, hooks: hooks)`. A crudder gets the hooks of its factory when it is created, and they cannot be changed later (`crudder.Hooks` is read-only).

## One entry for each transaction

A hook that writes for every row gives one log row for each write. To write them together, at the end of the transaction, a hook collects the writes and asks `session.BeforeCommitAsync(...)` to write them just before the commit: they are part of the same commit. After a rollback, `session.AfterRollbackAsync(...)` makes the hook forget the writes it collected, which were undone.

```csharp
// Program.cs: scoped, so each request collects its own writes
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<ICrudderHook, ActivityHistoryHook>();

// a hook that collects the writes of a transaction and writes them in one INSERT just before its commit
public sealed class ActivityHistoryHook : ICrudderHook
{
    private readonly List<CrudderChange> _pending = [];

    public async Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken)
    {
        // at the first write asks to write the history before the commit, when all the writes are there, and to forget them if the transaction is rolled back
        _pending.Add(change);
        if (_pending.Count == 1)
        {
            await session.BeforeCommitAsync(async ct =>
            {
                InsertQuery historyQuery = Query.InsertInto("activity_history");
                for (int index = 0; index < _pending.Count; index++)
                {
                    if (index > 0) historyQuery.NextRow();
                    historyQuery.Values(("table_name", _pending[index].Table.Name), ("action", _pending[index].Action.ToString()), ("row_key", string.Join(",", _pending[index].PrimaryKey)));
                }
                _pending.Clear();
                await session.ExecuteAsync(historyQuery, ct);
            }, cancellationToken);
            await session.AfterRollbackAsync(_ =>
            {
                _pending.Clear();
                return Task.CompletedTask;
            }, cancellationToken);
        }
    }
}
```

Outside your transactions a crudder with hooks writes in a transaction of its own, so each call of the crudder gives one INSERT; only on an external connection without a transaction the action runs at once. If writing the history fails, nothing of the transaction is committed.
