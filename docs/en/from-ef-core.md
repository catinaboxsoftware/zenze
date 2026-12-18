# From EF Core to Zenze

**English** · [Italiano](../it/from-ef-core.md)

[← Zenze](../../README.md) · [Documentation](README.md)

Zenze does not translate LINQ and does not track a graph of objects: you write the queries, and every read goes to the database. What you write instead:

| EF Core | Zenze |
|---|---|
| `DbContext` | `QuerySession` (connection and transaction) plus a `CrudderFactory` |
| `context.Users.FindAsync(id)` | `crudders.Create<UserCrudder>().SelectByPrimaryKeyAsync(id)`; it always reads the database, there is no tracked entity to return |
| `context.Users.Where(...).ToListAsync()` | `SelectWhereAsync(users.Table.Country.EqualTo("IT"))`, or a `SelectQuery` read with `SelectQueryAsync` |
| `AsNoTracking()` | not needed: nothing is tracked by a context, only the changed columns by each entity |
| `.Select(u => new UserDto(...))` | a `SelectQuery` with the columns of the DTO, read with `GetRowsAsync(query, read)` |
| `Skip`, `Take` | `Offset`, `Limit`, or the `limit` and `offset` of the crudder reads |
| `EF.Functions.Like(u.Name, pattern)` | `AddLike(u.Name, pattern, escape)` |
| `Add` / `AddRange` + `SaveChangesAsync` | `InsertAsync`, `InsertManyAsync` (key read back), `BulkInsertAsync` (no read back) |
| change tracking + `SaveChangesAsync` | the entity tracks its changed columns; `UpdateAsync` writes them |
| `Remove` + `SaveChangesAsync` | `DeleteAsync`, `DeleteWhereAsync` |
| `SaveChangesAsync` writing more entities in one transaction | each write is its own command: put them in `RunInTransactionAsync` |
| `ExecuteUpdateAsync`, `ExecuteDeleteAsync` | `UpdateQuery`, `DeleteQuery` (or the crudder's `DeleteWhereAsync`) |
| `Include`, `ThenInclude` | a query that selects only the columns of your DTO, with its joins, read with `GetRowsAsync` |
| lazy loading | none: every query is explicit, so no hidden N+1 queries |
| a navigation in a `Where` (`u.Sessions.Any(...)`) | `JoinTableMap` on the crudder, or `AddExists` / `In` with a subquery |
| `SaveChangesInterceptor` | `ICrudderHook`, run after the write of each entity, in its transaction |
| `DbTransactionInterceptor.TransactionCommitted` | `AfterCommitAsync` on the session |
| `Database.BeginTransactionAsync` | `RunInTransactionAsync`, or `BeginTransactionAsync` / `CommitTransactionAsync` on the session; the first two take `TransactionOptions` with the isolation level |
| `FromSql`, `Database.SqlQuery`, `Database.ExecuteSql` | `GetRowsAsync(sql, read, parameters)`, `GetScalarAsync`, `ExecuteAsync(sql, parameters)` |
| concurrency tokens (`[ConcurrencyCheck]`, row version) | `--concurrency-column` at generation, and `rowversion` without asking: see [Rows changed by someone else](parts-of-the-orm.md#rows-changed-by-someone-else) |
| `dotnet ef dbcontext scaffold` | `zenze scaffold` |
| in-memory provider for tests | tests on a real database (e.g. Testcontainers) |

Migrations are not generated from the model: write the change as a SQL script, apply it with [Zenze.Migrations](migrations.md#migrations) (or the tool you use), and run `zenze scaffold` again.
