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
- **Work outside the database.** A hook runs before the commit: what must happen only once the write is committed (a message, a cache) goes in `session.AfterCommitAsync(...)` from the hook.
- **When it does not run.** Writes without entities: `BulkInsertAsync`, `BulkInsertIgnoreAsync`, `BulkInsertUnnestAsync`, `BulkCopyAsync`, `BulkUpsertAsync`, `DeleteWhereAsync`, `DeleteAllAsync()`, queries written by hand; rows skipped by an `Ignore` variant or modifier.
- **Registration.** Every `ICrudderHook` registered in dependency injection is given to the `CrudderFactory` of every registration, in registration order; outside dependency injection pass them to `new CrudderFactory(session, hooks: hooks)`. A crudder gets the hooks of its factory when it is created, and they cannot be changed later (`crudder.Hooks` is read-only).
