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

A class with one property per column, in the `Entities` namespace. It derives from `EntityBase<TEntity>`, which implements `IEntity<TEntity>` and centralizes copying, cloning, hydration and bitmap change tracking: `Hydrate(source)` copies stored values and resets change tracking; `Hydrate(this)` accepts the current values without copying them. The generated class retains only column metadata, properties and typed copy assignments; the crudder calls the entity contract directly. It is **partial**: add your own members in the file written by hand.

`IEntity<TEntity>` exposes `CopyTo`, `Clone`, `Hydrate`, `ClearChangedColumns`, `MarkAllColumnsChanged`, `SetColumnChange`, `IsColumnChanged` and `GetOriginalValue`. `ClearChangedColumns()` accepts current values as stored without copying them; `Hydrate(source)` copies values, including every primary key component, and then calls it. `CopyTo(destination, includePrimaryKey: false)` preserves the destination keys by default; `Clone(includePrimaryKey: false)` keeps the new instance keys. Pass `true` to copy all primary key components as well. Non-key generated values are copied in either case. `SetColumnChange(column, true)` marks one column without changing its value or inventing an original value; `false` clears only that flag and its recorded original value.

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
- **Generated columns** (`AS (...)`) have an internal setter: only the crudder sets them, with the value read from the database.
- **ENUM columns** become an enumeration in `UserEnums`, in the `Enums` namespace (e.g. `UserEnums.Status.Active`), with the conversion from and to the text stored in the database.
- **Types**: `tinyint(1)` is `bool`, unsigned integers are unsigned types (PostgreSQL has none: after a migration an `INT UNSIGNED` column becomes `integer` or `bigint`, and the scaffold of the new database generates `int` or `long`), `date` is `DateOnly`, `uuid` is `Guid`; a MySQL or MariaDB `char(36)` or `binary(16)` is a `Guid` as `--guid-policy` says (by default only when listed with `--guid`).

## The TableMap

The map of the table, used to write queries: the table name, an optional alias, an optional schema and one typed `ColumnMap<T>` per column, named like the entity properties. `T` is the .NET type of the column (`ColumnMap<decimal>`, `ColumnMap<string?>` for a nullable column, `ColumnMap<UserEnums.Status>` for an ENUM column): the conditions, `Set` and `Value` on it accept only values of that type, and write them as the database stores them (an enumeration as its text, a GUID as text where the column stores it so, a cast to a PostgreSQL enumeration).


Column maps also carry the database behavior used by `CrudderBase`:

| Flag | Meaning |
|---|---|
| `IsPrimaryKey` | The column belongs to the primary key; `ITableMap.PrimaryKey` retains its declared component order. |
| `IsGenerated` | The column is calculated by the database and is omitted from INSERT and UPDATE. |
| `IsAutoIncrement` | The database assigns an incremental number when the column is omitted on insert. |
| `IsSetOnInsert` | The database can supply an insert value: a default, implicit NULL, auto-increment or calculated value. |
| `IsUpdatedOnUpdate` | The database can update the value automatically through a calculation or `ON UPDATE`. |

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
| `SelectQueryAsync(query)` | runs your `SelectQuery` and reads its rows as entities, finding the columns by name |
| `CountAsync()`, `CountWhereAsync(condition)`, `CountDistinctAsync()`, `CountDistinctWhereAsync(condition)` | `COUNT(*)`, `COUNT(DISTINCT key)` |
| `InsertAsync(entity)` | `INSERT` of the columns set, then reads back the key, the defaults and the generated columns (with `RETURNING` where available, otherwise `LAST_INSERT_ID()` and a select by key, in a transaction) |
| `InsertManyAsync(entities)` | `InsertAsync` for every entity, sent in batches of 500 entities, one round trip each, when the driver supports batches (otherwise one at a time) |
| `BulkInsertAsync(entities)` | multi-row `INSERT`s, the fastest, without reading back and without hooks |
| `BulkInsertUnnestAsync(entities)` (`Zenze.Orm.PostgreSql`) | one `INSERT ... SELECT unnest(...)` with an array for each column, without the limit of 65,535 parameters; no array columns, no read back, no hooks |
| `BulkCopyAsync(entities)` (`Zenze.Orm.PostgreSql.Npgsql`) | binary `COPY` of PostgreSQL, faster than `BulkInsertAsync` for thousands of rows; no skipping of refused rows, no read back, no hooks |
| `UpdateAsync(entity)`, `UpdateManyAsync` | `UPDATE` of the changed columns by primary key; nothing runs when nothing changed |
| `InsertIgnoreAsync`, `InsertManyIgnoreAsync`, `BulkInsertIgnoreAsync` | the same, skipping the rows the database refuses, as the database does it (see below); a skipped row is not read back, keeps its changes (except with `BulkInsertIgnoreAsync`) and runs no hook |
| `UpdateIgnoreAsync`, `UpdateManyIgnoreAsync`, `DeleteIgnoreAsync`, `DeleteManyIgnoreAsync`, `DeleteWhereIgnoreAsync`, `DeleteAllIgnoreAsync` (`Zenze.Orm.MySql`; `Zenze.Orm.Sqlite` has the update ones) | the same, skipping the rows the database refuses with `UPDATE IGNORE` and `DELETE IGNORE` (MySQL, MariaDB) or `UPDATE OR IGNORE` (SQLite); where the database has no such statement (PostgreSQL, SQL Server, and `DELETE` on SQLite) it refuses it with `NotSupportedException` when the query is built |
| `RefreshAsync(entity)` | reads the row again |
| `DeleteAsync(entity)`, `DeleteManyAsync(entities)`, `DeleteWhereAsync(where)` | `DELETE` by key (one statement per entity, in a transaction for more entities), or by conditions (never with empty conditions) |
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
