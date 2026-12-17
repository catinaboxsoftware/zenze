# Deep dive: the scaffold command

**English** · [Italiano](../it/scaffold.md)

[← Zenze](../../README.md) · [Documentation](README.md)

```
zenze scaffold --provider <name> --output <directory> --namespace <namespace> [options]
```

| Option | Meaning |
|---|---|
| `--output <directory>` | The directory of the generated code. One directory per generated model set (root schema and referenced dependencies): the files of tables that no longer exist are deleted from its generated folders (`Entities/Generated`, `Enums`, `TableMaps`, `Crudders/Generated`, `Readers/Generated`; with `--mode query` only `Enums` and `TableMaps`). |
| `--namespace <namespace>` | The root namespace: the code goes in its `Entities`, `TableMaps`, `Crudders`, `Readers` and `Enums` namespaces. |
| `--mode <mode>` | What is generated: `orm` (default) the entities, the table maps, the crudders and the enumerations, for `Zenze.Orm`; `query` only the table maps and the enumerations, for the query builder of `Zenze.Queries` (see [Only the query builder](#only-the-query-builder)). |
| `--connection <string>` | The connection string; by default the `ZENZE_CONNECTION` environment variable. The database read is the one of the connection (for PostgreSQL, the current schema: the first of the `search_path`; for SQL Server, the default schema of the user, usually `dbo`; for SQLite, the `main` database of the file, e.g. `Data Source=app.db`). |
| `--provider <name>` | Required: `mysql`, `mariadb`, `postgresql`, `sqlite` or `sqlserver`. |
| `--singularize` | Entity names in the English singular: `users` gives `User`, `order_items` gives `OrderItem`. By default an entity is named like its table, in PascalCase (`Users`). |
| `--entity-suffix <suffix>` | The suffix of the entity names, `Entity` by default, added as `--entity-suffix-policy` says. |
| `--entity-suffix-policy <policy>` | `auto` (default): the suffix only on the names that clash with a .NET type used by the generated code or with a part of the namespace (`Task` gives `TaskEntity`); `all`: on every name computed from a table (`users` gives `UsersEntity`). The names chosen with `--entity-name` stay as they are. |
| `--entity-name <[schema.]table=Name>` | The entity name of a table, chosen by hand; repeatable (e.g. `--entity-name utenti=Utente` for tables named in another language). |
| `--exclude-table <table>` | A table left out of the generated code, e.g. the table of a migration tool; repeatable. A name that is not a table of the database is refused. |
| `--exclude-column <[schema.]table.column>` | A column left out of the generated code, e.g. of a type without a .NET one (`geography` on SQL Server, `point` on PostgreSQL and MySQL); repeatable. The crudder never reads nor writes it: use it with SQL text. A table of another schema, read because a relation needs it, is named with its schema (`geo.places.area`). It must accept NULL or have a default, unless only the maps are generated with `--mode query`, and cannot belong to a key. |
| `--view <name>` | A view to generate, only for reading, or `*` for all of them (see [Views](parts-of-the-orm.md#views)); repeatable. A name that is not a view is refused. |
| `--json-column <[schema.]table.column=Type>` | A column with JSON text read and written as an object of a type of yours, with its namespace (see [Objects in a JSON column](parts-of-the-orm.md#objects-in-a-json-column)); repeatable. |
| `--concurrency-column <[[schema.]table.]column>` | A column that changes at every update, with which the crudder refuses to change a row changed by someone else after it was read (see [Rows changed by someone else](parts-of-the-orm.md#rows-changed-by-someone-else)). The name alone means every table that has it; repeatable. |
| `--check` | Writes nothing, and exits with 1 when the code does not match the database. |
| `--guid-policy <policy>` | Which MySQL, MariaDB and SQLite columns are `Guid`: `manual` (default) the `uuid` columns and the ones listed with `--guid`; `auto` every `uuid`, `char(36)` and `binary(16)` column; `never` none (`uuid` and `char(36)` are `string`, `binary(16)` is `byte[]`). On PostgreSQL `uuid` is always `Guid`, since Npgsql cannot read nor compare it as text, so `never` is refused; on SQL Server `uniqueidentifier` is always `Guid`, with the same rule. On SQLite the declared types `UUID`, `GUID` and `UNIQUEIDENTIFIER` count as `uuid`, while `binary(16)` and `BLOB(16)` stay `byte[]`, since Microsoft.Data.Sqlite writes GUIDs as text. The generated code writes `char(36)` and `uuid` GUIDs as text and reads them in either form, so they work with any `GuidFormat` of MySqlConnector; `binary(16)` as `Guid` needs the `GuidFormat` that matches the stored bytes (e.g. `GuidFormat=Binary16`), and with such a format every `binary(16)` column must be read as `Guid`. A `char(36)` column holding text other than GUIDs needs `GuidFormat=None`, since by default MySqlConnector reads every `char(36)` as a GUID. |
| `--guid <[schema.]table.column>` | A `char(36)` or `binary(16)` column read as `Guid`, with `--guid-policy manual`; repeatable. |
| `--custom-relations <file>` | Adds the ordered relation paths from a JSON file (see [Custom relations](#custom-relations)). |
| `--schema-alias <physical=generated>` | Replaces an exact schema name in generated metadata; repeatable (see [Schema aliases](#schema-aliases)). |
| `--help` | Shows the usage. |

The exit code is 0 on success, 1 for database, schema or file errors, or when `--check` finds code that does not match, 2 for wrong arguments.

**In a CI.** Apply the migrations to an empty database, then run the same command with `--check`: it fails when someone changed the schema without generating the code again, and lists the files. It ignores your partial files and the line endings. A new version of the tool can generate different code: run it again after an upgrade.

**What is generated.** Base tables, and the views asked for with `--view`; columns with comments as documentation; primary keys; auto-increment and identity keys, and the SQLite rowid (read back on insert); generated columns (read-only, read back after writes); columns with `ON UPDATE` (read back after updates); ENUM columns and PostgreSQL enumeration types (an enumeration with conversions; on PostgreSQL the values are cast, since it does not convert a text parameter). On PostgreSQL the values of `citext` and `char(n)` columns are cast too: compared with a text parameter, `citext` would not ignore the case and neither would use its index. A condition on a column written by name (`AddComparison("u.email", ...)`) does not know its type, so it needs the cast by hand: `SqlExpression.Cast(SqlExpression.Value("a@x.it"), "citext")`, with `"bpchar"` for `char(n)`. On SQL Server `varchar` and `datetime` columns are marked in the map, so that their parameters have the type of the column, and so are the tables with triggers (see [Databases and dialects](databases-and-dialects.md)). Foreign keys generate methods to read the referenced row and the referencing rows when both tables are included in the scaffold.

**Primary keys.** Every table needs a primary key: the crudder reads and writes the rows by key, and the scaffold refuses a schema with tables that have none, naming them all. Add the key, or leave the table out with `--exclude-table` (e.g. a log or a table of a tool).

**Names.** Table and column names become PascalCase (`created_at` and `createdAt` give `CreatedAt`, `CREATED_AT` gives `CreatedAt`). A name that would not compile gets a suffix: an entity named like a .NET type the generated code uses (`Task`, `Type`, `File`...) or like a part of the namespace gets the entity suffix (`Entity` by default); a column named like a member of the generated classes gets `Column`. Two tables that give the same class name are refused: choose one name with `--entity-name`.

**For an AI assistant.** `zenze guide` prints a guide to write code with the installed version of Zenze: save it in your project (e.g. `zenze guide > docs/zenze.md`) and tell the assistant to read it. The last version is [llms.txt](../../llms.txt).

**Run it again** whenever the schema changes: the generated files follow the schema, your partial files stay as they are. Internal models without an explicit alias remain independent of the source database name; cross-schema models and explicit schema aliases retain a generated schema reference that can be resolved at runtime (see [More databases, schemas and tenants](schemas-and-tenants.md#more-databases-schemas-and-tenants)).

## Custom relations

`--custom-relations customRelations.json` reads a JSON file containing an array of paths. Each path is an ordered array of `TableRelation` objects. It adds explicit paths to the direct foreign keys read from the database; the generator does not infer arbitrary paths from matching column names. Extra columns on an association table do not prevent a custom many-to-many path.

For tables `user(userId)`, `userProfile(userId, profileId, role)` and `profile(profileId)`, save this as `customRelations.json`:

```json
[
  [
    {
      "sourceTable": "user",
      "targetTable": "userProfile",
      "cardinality": "OneToMany",
      "columns": [["userId", "userId"]]
    },
    {
      "sourceTable": "userProfile",
      "targetTable": "profile",
      "cardinality": "ManyToOne",
      "columns": [["profileId", "profileId"]]
    }
  ]
]
```

Each `columns` item contains exactly two existing column names: `[sourceColumn, targetColumn]`. Multiple pairs are combined with `AND`; their order is preserved, including when the path is reversed. The next step must start at the table and schema reached by the previous step. A step may repeat a table: supply a distinct map occurrence and SQL alias for each use. Custom column equalities are explicit SQL declarations: type compatibility follows the database, not equality of the CLR types used to read the columns.

| Field | Contract |
|---|---|
| `sourceTable`, `targetTable` | Physical table names, before C# naming transformations. |
| `cardinality` | Required: `OneToOne`, `OneToMany`, `ManyToOne` or `ManyToMany`. |
| `columns` | A nonempty array of two-element string arrays. |
| `sourceSchema`, `targetSchema` | Optional generated schema names, after `--schema-alias`. Without them the first step is internal to the root schema and later steps continue in the preceding schema. For a cross-schema step specify both ends. |

```bash
zenze scaffold --provider mysql --output Data --namespace App.Data \
  --custom-relations customRelations.json \
  --schema-alias 'tenant_123=tenant_#'
```

The generator produces the forward method and the reversed path on the final table. Here they are `GetRelatedProfileListByUserIdAsync` and `GetRelatedUserListByProfileIdAsync`. Direct FK methods remain available, including the list of `userProfile` associations with their `role` values.

Automatic foreign keys are `ManyToOne`, with a `OneToMany` inverse; `UNIQUE` constraints do not change the inverse list contract. A custom path returns a list when any step is `OneToMany` or `ManyToMany`. A single-valued path returns null when absent and throws if multiple rows match. A direct foreign key filters the related table by the values of the entity, and a NULL value returns null or an empty list without querying. Multi-step paths start from the source row, identified by its primary key, and join the related tables with `DISTINCT`, returning each destination row once even when several association rows lead to it. These methods read data: they do not synchronize relationship writes or apply undeclared filters to association columns.

```csharp
using System.Collections.Generic;
using System.Threading.Tasks;
using App.Data.Crudders;
using App.Data.Entities;
using App.Data.TableMaps;
using Zenze.Orm;

// Reads profiles through the association, creating all path maps internally.
public sealed class UserProfiles(CrudderFactory crudders)
{
    public Task<List<Profile>> ReadAsync(User user)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        return users.GetRelatedProfileListByUserIdAsync(user);
    }
}
```

Relationship methods accept the source entity and an optional cancellation token. They create one map per path occurrence with distinct SQL aliases through the shared `TableMapFactory`. Internal steps inherit the previous map's already resolved schema; cross-schema steps resolve their generated destination reference with that previous map as context. All steps execute on the source crudder session and transaction. Composite key names concatenate columns in declared pair order; direct FK method names use the referencing columns. Different paths producing the same method name are rejected rather than silently renamed. Unknown JSON properties, missing cardinality, invalid column pairs, disconnected steps and missing table models are errors before generated files are written.

The CLI also reads the table models required by cross-schema foreign keys and custom paths, recursively following their declared foreign keys, and generates those dependencies in the same output and namespace. It does not generate every table of an external schema. If model class names collide, use qualified names such as `--entity-name shared.user=SharedUser`. Root `--exclude-table` exclusions are respected; an explicit custom path cannot reference an excluded model. SQLite CLI scaffolding reads `main` only: external attached-schema models must be supplied programmatically to the generator. With `--mode query`, the table maps are generated but ORM relation methods are not.

For imported models, use a physical-schema-qualified GUID override such as `--guid shared.profile.public_id`. Unqualified `--guid profile.public_id` applies to the root schema only. Qualified overrides are passed to the matching model reader and are rejected if the referenced model is not generated, except for explicitly excluded root tables whose overrides were already validated during the catalog read. These names are read before applying schema aliases; a qualified schema name must match its physical casing exactly.

## Schema aliases

`--schema-alias 'tenant_123=tenant_#'` is repeatable and translates an exact physical schema name into a generated reference. It does not select the database to read, rename database objects, change CLR namespaces or perform wildcard replacement. Each physical name is translated once; if the same key is repeated, the last value wins. Custom relation schemas use the generated names, so the file is reusable across representative tenant databases. Ambiguous reverse mappings to several physical schemas are rejected when discovering custom dependencies.

Internal relations need no explicit schema. Cross-schema models retain their generated schema reference as `DefaultSchema`; an explicitly mapped root schema does too. The factory uses the model default before its own default; an explicit schema argument overrides it, and an explicit null still means the connection default. The mapping also covers fixed owners of PostgreSQL enum/domain cast types.

```csharp
using Microsoft.Extensions.Hosting;
using Zenze.Orm;
using Zenze.Providers.MySql;

// Resolves the generated schema reference when creating maps in the current scope.
HostApplicationBuilder builder = Host.CreateApplicationBuilder();
builder.Configuration["ConnectionStrings:Default"] = "Server=localhost;User ID=app;Password=example";
builder
    .AddZenzeMySql()
    .AddZenzeOrm((services, context) => context.SchemaReference == "tenant_#" ? "tenant_456" : context.SchemaReference);
```

The callback receives the current scope's `IServiceProvider` and a `SchemaResolutionContext` containing `SchemaReference`, optional `CallerTable` with its already resolved schema, and optional `Session`. `TableMapFactory` resolves table and fixed type schemas before constructing maps; constructors receive only resolved names and do not call the resolver. `CrudderFactory` uses the same scoped factory. Without a callback, references are literal, including `tenant_#`; `#` has no built-in substitution meaning. Existing maps supplied to a crudder are kept unchanged. Without the ORM, register `services.AddZenzeTableMaps(...)` or create a `TableMapFactory` instance with its resolver. An alias changes a schema name only: every table in a path must still be accessible on the same connection.

## Only the query builder

To write queries in code without the ORM, generate only the table maps and the enumerations with `--mode query`, add the package of your database without `Zenze.Orm`, and register it without `AddZenzeOrm()`:

```bash
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --mode query
```

```
Data/Shop/
  Enums/       UserEnums.g.cs
  TableMaps/   UserTableMap.g.cs, OrderTableMap.g.cs...
```

The maps and the enumerations depend on `Zenze.Queries` only, as the database packages do. Each scope gets its `QuerySession`, which runs the queries built with the maps. Register `services.AddZenzeTableMaps(...)` and inject `TableMapFactory` to apply the registered schema and its resolver without the ORM. When constructing maps directly, pass the schema explicitly, for example `new OrderTableMap("o", target.Schema)`, where `target` is the registration’s `DatabaseTarget` (keyed when applicable).

```csharp
// a service that reads the paid orders of a user with the query builder only
public sealed class OrderQueries(QuerySession session)
{
    public async Task<List<(int Id, decimal Total)>> GetPaidAsync(int userId)
    {
        OrderTableMap o = new("o");
        SelectQuery paidQuery = Query
            .Select(o.Id, o.Total)
            .From(o)
            .Where(o.UserId.EqualTo(userId).AddAnd(o.Status.EqualTo("paid")))
            .OrderBy(o.Id);
        return await session.GetRowsAsync(paidQuery, reader => (reader.GetInt32(0), reader.GetDecimal(1)));
    }
}
```

Run with `--mode query` on a directory generated before for the ORM, the scaffold updates the maps and the enumerations and leaves the folders `Entities` and `Crudders` as they are, saying so: delete them if the ORM is no longer used.
