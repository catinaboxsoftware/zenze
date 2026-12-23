# The parts of the Orm: Entity, TableMap and Crudder

**English** · [Italiano](../it/parts-of-the-orm.md)

[← Zenze](../../README.md) · [Documentation](README.md)

For a table `users` Zenze generates an entity, a map and a crudder, plus the enumerations of its ENUM columns, in four folders and namespaces:

```
Data/Shop/
  Entities/           User.cs (yours)        Generated/User.g.cs
  Enums/              UserEnums.g.cs
  TableMaps/          UserTableMap.g.cs
  Crudders/           UserCrudder.cs (yours) Generated/UserCrudder.g.cs
```

The generated parts (`.g.cs`) are overwritten at every generation; the parts written by hand are created once, empty, and never touched again.

## The Entity

A class with one property per column, in the `Entities` namespace. It derives from `EntityBase<TEntity>`, which centralizes copying, cloning, hydration and bitmap change tracking: `Hydrate(source)` copies stored values and resets change tracking; `Hydrate(this)` accepts the current values without copying them. The generated class retains only column metadata, properties and typed copy assignments; the crudder calls the entity contract directly. It is **partial**: add your own members in the file written by hand.

`EntityBase<TEntity>` exposes `CopyTo`, `Clone`, `Hydrate`, `ClearChangedColumns`, `MarkAllColumnsChanged`, `SetColumnChange`, `IsColumnChanged` and `GetOriginalValue`. `ClearChangedColumns()` accepts current values as stored without copying them; `Hydrate(source)` copies values, including every primary key component, and then calls it. `CopyTo(destination, includePrimaryKey: false)` preserves the destination keys by default; `Clone(includePrimaryKey: false)` keeps the new instance keys. Pass `true` to copy all primary key components as well. Non-key generated values are copied in either case. `SetColumnChange(column, true)` marks one column without changing its value or inventing an original value; `false` clears only that flag and its recorded original value.

```csharp
// Entities/User.cs: the part written by hand, never overwritten by the scaffold
namespace Shop.Data.Entities;

public partial class User
{
    public string Initial => Name[..1];
}
```

- **Change tracking.** Every setter marks its column. An insert writes only the columns you set, so the others take the **default of the database**; an update writes only the changed columns. `MarkAllColumnsChanged()` marks every column (e.g. to insert a copy of an entity read from the database). The crudder identifies tracked columns through their maps; the entity owns the name-to-bit mapping, independently of column order in the crudder or map.
- **Original values.** After a read or a write, the setter keeps the value before the first change; the hooks receive old and new values.
- **Generated columns** (`AS (...)`) have an internal setter: only the crudder sets them, with the value read from the database. A `rowversion` has a public one, to put back the value that came from a form.
- **ENUM columns** become an enumeration in `UserEnums`, in the `Enums` namespace (e.g. `UserEnums.Status.Active`), with the conversion from and to the text stored in the database.
- **Types**: `tinyint(1)` is `bool`, unsigned integers are unsigned types (PostgreSQL has none: after a migration an `INT UNSIGNED` column becomes `integer` or `bigint`, and the scaffold of the new database generates `int` or `long`), `date` is `DateOnly`, `uuid` is `Guid`; a MySQL or MariaDB `char(36)` or `binary(16)` is a `Guid` as `--guid-policy` says (by default only when listed with `--guid`).

## The TableMap

The map of the table, used to write queries: the table name, an optional alias, an optional schema and one typed `ColumnMap<T>` per column, named like the entity properties. `T` is the .NET type of the column (`ColumnMap<decimal>`, `ColumnMap<string?>` for a nullable column, `ColumnMap<UserEnums.Status>` for an ENUM column): the conditions, `Set` and `Value` on it accept only values of that type, and write them as the database stores them (an enumeration as its text, a GUID as text where the column stores it so, a cast to a PostgreSQL enumeration).


Column maps also carry the database behavior used by `CrudderBase`:

| Flag | Meaning |
|---|---|
| `IsPrimaryKey` | The column belongs to the primary key; `TableMapBase.GetPrimaryKey()` retains its declared component order. |
| `IsGenerated` | The column is calculated by the database and is omitted from INSERT and UPDATE. |
| `IsAutoIncrement` | The database assigns an incremental number when the column is omitted on insert. |
| `IsSetOnInsert` | The database can supply an insert value: a default, implicit NULL, auto-increment or calculated value. |
| `IsUpdatedOnUpdate` | The database can update the value automatically through a calculation or `ON UPDATE`. |
| `IsConcurrencyToken` | The column changes at every update: the crudder uses it to refuse the change of a row changed by someone else (see [Rows changed by someone else](#rows-changed-by-someone-else)). |

A column with `DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP` has `IsGenerated = false`, `IsSetOnInsert = true` and `IsUpdatedOnUpdate = true`; it remains explicitly writable. Calculated columns imply both value-effect flags, and auto-increment implies `IsSetOnInsert`. Default values are read from the database catalog, including PostgreSQL domain defaults. Trigger effects require explicit column metadata in the schema supplied to the generator.

The common crudder filters columns before converting values, keeps CLR values for hooks, and decides row rereads from these flags. Fully specified regular inserts without automatic values and regular updates without automatic changes accept the written values without rereading; Ignore operations retain their readback behavior. Bulk inserts continue to omit readback and hooks explicitly. Generated crudders provide typed column access rather than repeating these rules.

```csharp
// a map with an alias: its columns are written with the alias
UserTableMap u = new("u");   // or new TableMapFactory().Create<UserTableMap>("u")
SelectQuery emailsQuery = Query
    .Select(u.Email)
    .From(u);                // SELECT `u`.`email` FROM `users` AS `u`

// a map with an alias and a schema (on MySQL and MariaDB, the database)
UserTableMap c = new("c", "common");
SelectQuery commonQuery = Query
    .Select(c.Email)
    .From(c);                // SELECT `c`.`email` FROM `common`.`users` AS `c`
```

A map is immutable, so it can be shared by more queries and crudders; to use the same table twice in a query (e.g. a self join), create two maps with different aliases.

## The Crudder

The class that reads and writes the rows of one table, built on `CrudderBase`. Create it from the `CrudderFactory`, use it, drop it: it keeps the joins you add, so it is not meant to be shared. Its constructor is private: a crudder is created only by a factory, which gives it the session, the hooks and the default schema (`crudders.Create<UserCrudder>()`, or `crudders.Create<UserCrudder, UserTableMap>(map)` on a map created before).

Foreign keys also generate `GetRelated[Table]By[Column]Async(entity)` on the referencing crudder and `GetRelated[Table]ListBy[Column]Async(entity)` on the referenced crudder. `[Table]` is the generated entity name; for composite keys, `[Column]` concatenates the generated property names in foreign key order. These methods return one entity or a list, create their maps internally through the caller's table map factory and use its session and transaction, and return null or an empty list without querying when a direct foreign key value is NULL. Only relationships between tables included in the scaffold are generated; joins remain explicit.

The `List` methods also take `where`, `orderBy` and `limit`: `where` and `orderBy` are functions of the table map of the related rows (`table => new PredicateCollection().AddComparison(table.Status, "open")`, `table => [(table.CreatedAt, SortDirection.Descending)]`), because the generated code reads the related table under an alias. When the relation is one-to-many on a single column that is not an enumeration, the referenced crudder has a second method with the same name that takes `IEnumerable<TEntity>` and returns an `ILookup` of the related entities by the value of the column, with one query for each chunk of distinct values, sized on the parameters the dialect allows, instead of one for each entity; an entity without related rows gives an empty group. The groups compare the values as they are read: two values that only the database considers equal, for the case (`citext`, a case-insensitive collation) or the trailing spaces (`char(n)`), are in different groups.

| Method | SQL |
|---|---|
| `SelectByPrimaryKeyAsync(id, lockMode, lockWait)` | `SELECT` of the mapped columns `WHERE` key, `LIMIT 1`, with the row lock if asked |
| `SelectAllAsync(limit, offset, orderBy, lockMode, lockWait)`, `SelectWhereAsync(where, limit, offset, orderBy, lockMode, lockWait)` | ordered by primary key, or by the columns of `orderBy` (`[(table.Name, SortDirection.Descending)]`) and then the primary key; optionally paged; `lockMode` (`LockMode.Update` or `LockMode.Share`, with `lockWait`) adds `FOR UPDATE` or `FOR SHARE` and needs a transaction |
| `SelectFirstAsync(orderBy, lockMode, lockWait)`, `SelectFirstWhereAsync(where, orderBy, lockMode, lockWait)` | the first row (`LIMIT 1`), in the same order as the reads above, or null |
| `ExistsAsync()`, `ExistsWhereAsync(where)` | `SELECT` of the key with `LIMIT 1`: whether a row exists, or matches |
| `SelectDistinctAllAsync`, `SelectDistinctWhereAsync` | the same with `SELECT DISTINCT` |
| `SelectStreamingAllAsync(limit, offset, orderBy)`, `SelectStreamingWhereAsync(where, limit, offset, orderBy)` | the same reads, one entity at a time with `await foreach` (see [One row at a time](#one-row-at-a-time)) |
| `SelectQueryAsync(query)` | runs your `SelectQuery` and reads its rows as entities, finding the columns by name |
| `CountAsync()`, `CountWhereAsync(condition)`, `CountDistinctAsync()`, `CountDistinctWhereAsync(condition)` | `COUNT(*)`, `COUNT(DISTINCT key)` |
| `InsertAsync(entity)` | `INSERT` of the columns set, then reads back the key, the defaults and the generated columns (with `RETURNING` where available, otherwise `LAST_INSERT_ID()` and a select by key, in a transaction) |
| `InsertManyAsync(entities)` | `InsertAsync` for every entity, sent in batches of 500 entities, one round trip each, when the driver supports batches (otherwise one at a time); when every column of the table is written, so that nothing is read back, the rows go in multi-row `INSERT`s inside the batch |
| `BulkInsertAsync(entities)` | multi-row `INSERT`s, the fastest, without reading back and without hooks |
| `BulkInsertUnnestAsync(entities)` (`Zenze.Orm.PostgreSql`) | one `INSERT ... SELECT unnest(...)` with an array for each column, without the limit of 65,535 parameters; no array columns, no read back, no hooks |
| `BulkCopyAsync(entities)` (`Zenze.Orm.PostgreSql.Npgsql`) | binary `COPY` of PostgreSQL, faster than `BulkInsertAsync` for thousands of rows; no skipping of refused rows, no read back, no hooks |
| `UpsertAsync(entity, keyColumns, updateColumns)`, `BulkUpsertAsync(entities, keyColumns, updateColumns)` | inserts, or updates the row with the same key (see [Upsert](#upsert)) |
| `UpdateAsync(entity)`, `UpdateManyAsync` | `UPDATE` of the changed columns by primary key; nothing runs when nothing changed. More entities are updated in a transaction, one statement each, sent in batches of 500 (with the reading of the rows the database changes) when the driver supports batches and the table has no concurrency column or triggers |
| `InsertIgnoreAsync`, `InsertManyIgnoreAsync`, `BulkInsertIgnoreAsync` | the same, skipping the rows the database refuses, as the database does it (see below); a skipped row is not read back, keeps its changes (except with `BulkInsertIgnoreAsync`) and runs no hook |
| `UpdateIgnoreAsync`, `UpdateManyIgnoreAsync`, `DeleteIgnoreAsync`, `DeleteManyIgnoreAsync`, `DeleteWhereIgnoreAsync`, `DeleteAllIgnoreAsync` (`Zenze.Orm.MySql`; `Zenze.Orm.Sqlite` has the update ones) | the same, skipping the rows the database refuses with `UPDATE IGNORE` and `DELETE IGNORE` (MySQL, MariaDB) or `UPDATE OR IGNORE` (SQLite); where the database has no such statement (PostgreSQL, SQL Server, and `DELETE` on SQLite) it refuses it with `NotSupportedException` when the query is built |
| `RefreshAsync(entity)` | reads the row again |
| `DeleteAsync(entity)`, `DeleteManyAsync(entities)`, `DeleteWhereAsync(where)` | `DELETE` by key (one statement per entity, in a transaction for more entities, sent in batches of 500 when the driver supports batches and the table has no concurrency column or triggers), or by conditions (never with empty conditions) |
| `DeleteAllAsync()` | `DELETE` of every row, with no conditions: the explicit way to empty the table (a `DELETE`, not a `TRUNCATE`: it fires triggers and does not reset auto-increment values) |

The `Ignore` variants use the native form of each database, with its meaning:

| Database | Insert | Update | Delete |
|---|---|---|---|
| MySQL | `INSERT IGNORE`: skips the rows that conflict on a unique key or break a foreign key or a CHECK, and turns other errors (e.g. a value too long) into warnings, adjusting the value | `UPDATE IGNORE`, the same; the row is read back | `DELETE IGNORE`: skips the rows that break a foreign key, which are not counted |
| MariaDB | `INSERT IGNORE`, as MySQL | refused: MariaDB does not tell the rows `UPDATE IGNORE` skips | `DELETE IGNORE`, as MySQL |
| PostgreSQL | `ON CONFLICT DO NOTHING`: skips only the unique key and exclusion constraint conflicts | none: PostgreSQL has no such `UPDATE` | none: PostgreSQL has no such `DELETE` |
| SQLite | `INSERT OR IGNORE`: skips UNIQUE, PRIMARY KEY, NOT NULL and CHECK violations, not the foreign keys | `UPDATE OR IGNORE`, the same | none: SQLite has no such `DELETE` |
| SQL Server | refused: use an `InsertQuery` with `OnConflictIgnore` and the columns of the key | none | none |

Update and delete skip the refused rows only where the database has a way to do it, so their Ignore forms come with the provider packages: `await users.UpdateIgnoreAsync(user)` with `Zenze.Orm.MySql` or `Zenze.Orm.Sqlite`, or `Ignore()` on an `UpdateQuery` or a `DeleteQuery` with `Zenze.Providers.MySql` or `Zenze.Providers.Sqlite` (on the core queries, `AddModifier(IgnoreModifier.Instance)` is the same, and `Insert` has `Ignore()` itself). The dialect writes the modifier, and refuses it where the database has none, as the table shows. MariaDB does not tell the rows `UPDATE IGNORE` skips, so the crudder refuses it there with `NotSupportedException` (an `UpdateQuery` with `Ignore()` still runs). The insert is available everywhere but on SQL Server, so its Ignore forms are on the crudder itself. Each write is tagged with the name of the method called, e.g. `/* UserCrudder.UpdateIgnoreAsync */`.

To skip only the unique key conflicts on every database, write the insert with `OnConflictIgnore()` (on SQL Server with the columns of the key). `BulkInsertIgnoreAsync` does not read the rows back, so it cannot tell the skipped ones: it clears the changes of every entity, as `BulkInsertAsync` does.

Every query is tagged with the crudder and the method that ran it, so a DBA can find it in the logs:

```sql
/* UserCrudder.SelectWhereAsync */ SELECT `users`.`id`, `users`.`email` FROM `users` WHERE `users`.`country` = @p0 ORDER BY `users`.`id` ASC
```

**Joins.** A crudder can join other tables and filter its entities on them; only the columns of its table are read:

```csharp
public sealed class UserQueries(CrudderFactory crudders)
{
    // the users with at least one active session: the crudder joins the sessions and reads only the columns of users
    public async Task<List<User>> GetOnlineAsync()
    {
        UserCrudder users = crudders.Create<UserCrudder>("u");
        SessionTableMap s = crudders.TableMapFactory.Create<SessionTableMap>("s");
        users.JoinTableMap(s, users.Table.Id, s.UserId);   // INNER JOIN; also JoinType.Left, more column pairs or an ON condition
        return await users.SelectDistinctWhereAsync(s.Active.EqualTo(true));
    }
}
```

A join towards children returns an entity for each related row: use the `Distinct` methods to read each entity once.

**Hooks.** The crudders run the registered hooks after every write of an entity: see [Hooks](hooks.md#hooks).

## One row at a time

For an export or a report of many rows, `SelectStreamingAllAsync` and `SelectStreamingWhereAsync` read one entity at a time with `await foreach`, without keeping them all in memory:

```csharp
// writes every paid order to a file, keeping one in memory at a time
public sealed class OrderExport(CrudderFactory crudders)
{
    public async Task WriteAsync(TextWriter writer, CancellationToken cancellationToken)
    {
        OrderCrudder orders = crudders.Create<OrderCrudder>();
        await foreach (Order order in orders.SelectStreamingWhereAsync(orders.Table.Status.EqualTo("paid"), cancellationToken: cancellationToken))
        {
            await writer.WriteLineAsync($"{order.Id};{order.Total}");
        }
    }

    // to change the rows, read them in blocks instead: between one and the next the connection is free
    public async Task ArchiveAsync(CancellationToken cancellationToken)
    {
        OrderCrudder orders = crudders.Create<OrderCrudder>();
        int lastId = 0;
        while (true)
        {
            List<Order> block = await orders.SelectWhereAsync(orders.Table.Id.GreaterThan(lastId), limit: 1000, cancellationToken: cancellationToken);
            if (block.Count == 0)
            {
                return;
            }
            foreach (Order order in block)
            {
                order.Status = "archived";
            }
            await orders.UpdateManyAsync(block, cancellationToken);
            lastId = block[^1].Id;
        }
    }
}
```

- The query runs when the loop starts, and runs again at every loop on the same result. A LINQ filter on the result discards rows the database has already sent: put the conditions in the method.
- **Until the loop ends the session runs nothing else**: another command, a commit or a rollback throws an `InvalidOperationException` on every database (with a session class of yours, the error of the driver). Use another session inside the loop, or the blocks of the example.
- Leaving the loop early cancels the query. In a transaction it does not, since PostgreSQL would make the transaction unusable: the driver reads the remaining rows, so ask for the ones you need with `limit`.
- For less than some tens of thousands of rows the list is simpler and frees the connection at once.
- For your own classes and SQL, the session has `GetRowsStreamingAsync` (see [Rows onto objects](parts-of-zenze.md#rows-onto-objects)).

## Upsert

`UpsertAsync` inserts an entity or, when a row with the same key exists, updates it, in one statement:

```csharp
// saves a user found by email, which has a unique index: a new one is inserted, an existing one is updated
public sealed class UserImport(CrudderFactory crudders)
{
    public async Task<User> SaveAsync(string email, string name)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        User user = new() { Email = email, Name = name };
        await users.UpsertAsync(user, [users.Table.Email]);
        return user;   // with the key and the values of the row in the database
    }

    // updates only the name of the users that exist already
    public Task<int> SaveAllAsync(IEnumerable<User> imported)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        return users.BulkUpsertAsync(imported, [users.Table.Email], [users.Table.Name]);
    }
}
```

- Without key columns it uses the primary key; when the database still has to generate it (an auto-increment key at 0, or a key with a default not set on the entity) it is an insert. On MySQL the key that comes from a default is not read back, as with `InsertAsync`. The key columns need a primary key or a unique index on them. MySQL and MariaDB do not use them to find the row: they update the one in conflict on any unique key. When that is another row, MariaDB reads it back on the entity, while on MySQL the entity keeps its own values.
- The columns set on the entity are written, as by an insert. An entity read from the database has none set: call `MarkAllColumnsChanged()` first.
- Set every column of a composite key, also the ones with a default: without one of them it is an insert.
- With other key columns the auto-increment key is left to the database, and an existing row keeps its own.
- The row is read back and the hooks run with `CrudderAction.Upsert`, since not every database says whether it inserted or updated. `BulkUpsertAsync` does neither, and writes many rows for each statement; do not give it the same key twice: PostgreSQL and SQL Server refuse it within a statement. When the database generated the key, read the rows again before another upsert of the same entities, which do not know it.
- An identity key of SQL Server, and a `GENERATED ALWAYS AS IDENTITY` one of PostgreSQL, cannot be written, so use the columns of another unique key.

## Rows changed by someone else

Two people open the same order, and both save it: without a check, the second one overwrites the first without knowing. A **concurrency column**, which changes at every update, prevents it. Choose it when you generate the code:

```bash
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --concurrency-column version
```

`UpdateAsync` and `DeleteAsync` then look for the row with its key **and** the value of that column on the entity. When they do not find it, because the row was changed or deleted in the meantime, they write nothing and throw a `ConcurrencyException`:

```csharp
// updates an order, unless someone else changed it after it was read
public sealed class OrderEditor(CrudderFactory crudders)
{
    public async Task<bool> SetStatusAsync(Order order, string status)
    {
        OrderCrudder orders = crudders.Create<OrderCrudder>();
        order.Status = status;
        try
        {
            await orders.UpdateAsync(order);
            return true;
        }
        catch (ConcurrencyException)
        {
            await orders.RefreshAsync(order);   // the order as it is now, to show it again
            return false;
        }
    }
}
```

| Column | Who changes it |
|---|---|
| an integer that does not accept NULL (`version INT NOT NULL DEFAULT 1`) | the crudder, which adds 1 at every update |
| `rowversion` on SQL Server | the database; used without asking for it |
| `ON UPDATE CURRENT_TIMESTAMP(6)` on MySQL and MariaDB | the database; without the `(6)` two changes in the same second look the same |

- **Web forms.** Send the value with the form and set it on the entity before the update (`order.Version = form.Version`): it is the value the row is looked for with, as the key is.
- `UpdateManyAsync` and `DeleteManyAsync` undo everything at the first row changed by someone else; the exception has it in `Entity`, and the other entities go back as they were, so you can repeat the call after `RefreshAsync` on that one. When you roll back a transaction of yours, read its entities again.
- The check counts the rows updated: do not use `SET NOCOUNT ON` on SQL Server, nor `UseAffectedRows=true` with MySqlConnector.
- Only these methods check it. Queries written by hand, `DeleteWhereAsync` and the bulk loads do not, and a query must add 1 to the version itself. `UpsertAsync` refuses a table whose version the crudder increments. The `Ignore` variants check it but return 0 instead of throwing.

## Views

The scaffold leaves the views out, unless you ask for them with `--view`, by name or with `*` for all. A view gets a class for its rows, a map and a **reader**, which has the reads of a crudder and no writes:

```bash
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --singularize --view active_users
```

```csharp
// reads a page of the active users of a country from the view active_users
public sealed class ActiveUserList(CrudderFactory crudders)
{
    public Task<List<ActiveUser>> GetAsync(string country)
    {
        ActiveUserReader users = crudders.Create<ActiveUserReader>();
        return users.SelectWhereAsync(
            users.Table.Country.EqualTo(country),
            limit: 50,
            orderBy: [(users.Table.Name, SortDirection.Ascending)]);
    }
}
```

- The reader is in the `Readers` namespace, and the same factory creates it. It has the `Select`, `SelectStreaming`, `Exists` and `Count` methods, the joins and the batches.
- A view has no primary key, so the rows have an order only if you give one with `orderBy`: without it the pages are not stable, and SQL Server refuses `offset`. `CountDistinctAsync` and the `SelectDistinct` methods compare all the columns, which PostgreSQL refuses with `json` ones and SQL Server with `xml` ones.
- PostgreSQL and SQLite do not say which columns of a view are never NULL, so there every property accepts null. On SQLite a calculated column needs a type: write it with `CAST`. The integers of a SQLite view are `long`, also when the table has an `INT`.
- The materialized views of PostgreSQL are included. To leave some views out of `*`, use `--exclude-table`. Only the views in the schema of the connection can be generated.

## Objects in a JSON column

A column with JSON text is a `string`. With `--json-column` it is an object of a type of yours, written with its namespace:

```bash
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --singularize --json-column users.address=Shop.Models.Address
```

```csharp
// changes the city of the address, which is a JSON column of users
public sealed class AddressBook(CrudderFactory crudders)
{
    public async Task MoveAsync(int userId, string city)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        User? user = await users.SelectByPrimaryKeyAsync(userId);
        if (user?.Address == null)
        {
            return;
        }
        user.Address.City = city;
        user.Address = user.Address;   // a change inside the object is not seen: assign it again
        await users.UpdateAsync(user);
    }
}
```

- Every column that holds text can be read this way, also `json`, `jsonb` and `nvarchar(max)`, but not one of a key. Generic types work: `--json-column "users.tags=System.Collections.Generic.List<string>"`.
- The property always accepts null, also on a `NOT NULL` column, where the database refuses the null.
- The names are written in camelCase and read ignoring the case. Change it for the whole application with `JsonColumn.Options`, once at the start; with Native AOT give it the context generated for your types.
- Do not compare the column with an object: PostgreSQL refuses it on `json`, and MySQL finds nothing. To look inside the JSON write the function of your database with `SqlExpression.Func` or SQL text.
