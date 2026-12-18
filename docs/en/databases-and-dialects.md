# Databases and dialects

**English** · [Italiano](../it/databases-and-dialects.md)

[← Zenze](../../README.md) · [Documentation](README.md)

Each database has two packages: one with the dialect, which depends on no driver, and one named after the driver, which adds the driver and the registration and brings the first with it:

| Dialect package | Dialect | Driver package | Driver | Registration |
|---|---|---|---|---|
| `Zenze.Providers.MySql` | `MySqlDialect` | `Zenze.Providers.MySql.MySqlConnector` | MySqlConnector | `AddZenzeMySql`, `AddKeyedZenzeMySql` |
| `Zenze.Providers.MariaDb` | `MariaDbDialect` | `Zenze.Providers.MariaDb.MySqlConnector` | MySqlConnector | `AddZenzeMariaDb`, `AddKeyedZenzeMariaDb` |
| `Zenze.Providers.PostgreSql` | `PostgreSqlDialect` | `Zenze.Providers.PostgreSql.Npgsql` | Npgsql | `AddZenzePostgreSql`, `AddKeyedZenzePostgreSql` |
| `Zenze.Providers.Sqlite` | `SqliteDialect` | `Zenze.Providers.Sqlite.MicrosoftDataSqlite` | Microsoft.Data.Sqlite | `AddZenzeSqlite`, `AddKeyedZenzeSqlite` |
| `Zenze.Providers.SqlServer` | `SqlServerDialect` | `Zenze.Providers.SqlServer.MicrosoftDataSqlClient` | Microsoft.Data.SqlClient | `AddZenzeSqlServer`, `AddKeyedZenzeSqlServer` |

The dialect writes the same query in the syntax of its database: quoting, paging, functions, upserts, locks. What changes between them:

| | MySQL | MariaDB | PostgreSQL | SQLite | SQL Server |
|---|---|---|---|---|---|
| Identifiers | `` `name` `` | `` `name` `` | `"name"` | `"name"` | `[name]` |
| Paging | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` (`LIMIT -1` for an offset alone) | `TOP (n)`, or `OFFSET m ROWS FETCH NEXT n ROWS ONLY` (needs an ORDER BY) |
| RETURNING | no (crudders use `LAST_INSERT_ID()`) | on INSERT | on INSERT | on INSERT | on INSERT, as `OUTPUT` |
| Upsert | `AS new ON DUPLICATE KEY UPDATE` | `ON DUPLICATE KEY UPDATE ... VALUES()` | `ON CONFLICT ... EXCLUDED` | `ON CONFLICT ... EXCLUDED` | `MERGE ... WITH (HOLDLOCK)`, needs the key columns |
| FULL JOIN | no | no | yes | yes | yes |
| Row locks (`FOR UPDATE`, `FOR SHARE`) | yes | yes | yes | no: a write transaction locks the whole database | yes, as hints on each table (`UPDLOCK`, `REPEATABLEREAD`) |
| ROLLUP, CUBE, GROUPING SETS, GROUPING() | ROLLUP and GROUPING() | ROLLUP only | yes | no | yes |
| Index and optimizer hints | yes | yes (MariaDB before 12 ignores optimizer hints as comments) | no | no | table hints (`TableHint`) |

**Schema and database.** On MySQL and MariaDB a schema is a database, and the tables of more databases of the same server can be used in one query. On PostgreSQL a database contains schemas: the tables of more schemas can be used in one query, more databases need more connections. On SQL Server a database contains schemas, as on PostgreSQL. On SQLite a database is a file: the attached ones can be used in one query on the connection that attached them.

**SQLite.** SQLite stores each value with the type of the value, not of the column, and keeps the type declared on the column as it was written. The scaffold reads the declared types as MySQL would (`INT` is `int`, `INTEGER` and `BIGINT` are `long`, `BOOLEAN` and `TINYINT(1)` are `bool`, `DECIMAL` is `decimal`, `DATE`, `DATETIME` and `TIME` are dates and times) and the other names with the affinity rules of SQLite; a single `INTEGER PRIMARY KEY` is the rowid, read back on insert. Microsoft.Data.Sqlite writes dates, times and GUIDs (in uppercase) as text, so a `UUID` or `CHAR(36)` column can be a `Guid`, a `BLOB(16)` column is always `byte[]`; the SQLite dialect passes the decimals of the queries it writes as `double` (the parameters of raw SQL reach the driver as they are), since the driver would write them as text, which SQLite does not compare as numbers with expressions and aggregates. A `DECIMAL` column stores numbers with the precision of a `double`, not the exact decimals of MySQL and PostgreSQL. SQLite fits applications that keep their data in a file and local development without a server. The code generated from a MySQL or PostgreSQL schema also runs on a SQLite file with the same tables, but the types, `LIKE` (case-insensitive for ASCII letters), the collations and the locks behave differently: tests on SQLite do not replace tests on the real database.

**SQL Server.** SQL Server 2019 and later. What to know before using it:

- **Parameters.** The driver deduces the type of a parameter from its .NET value, which for SQL Server is often the wrong one. The dialect gives it: texts have a fixed size, so that their length does not give a plan each, dates are `datetime2`, and the generated maps compare `varchar` and `datetime` columns with their own type, so that the comparison uses their index (a `varchar` column whose collation has other characters than the one of the database keeps a Unicode parameter, which loses none). A condition on a column written by name does not know its type: for a `varchar` column pass `new DbParameterValue("a@x.it", DbType.AnsiString) { Size = 8000 }`.
- **Triggers.** The scaffold marks the tables with triggers (`hasTriggers: true` in the map). On them the crudder reads the row back after the triggers ran, and counts only the rows of its own statement, not the ones the triggers write. If you add the first trigger to a table, generate the code again: until then SQL Server refuses an insert that reads the row back (error 334), and the counts include the rows the trigger writes. A table whose foreign keys change another one in cascade is marked too, when that one has triggers. INSTEAD OF triggers are not supported by the read back.
- **Upsert.** `OnConflictUpdate` and `OnConflictIgnore` need the columns of the key, and the same key twice in one statement is an error. `Ignore()` and the `Ignore` inserts of the crudder are refused: SQL Server has no such INSERT.
- **Row locks.** `ForUpdate` keeps out the other `ForUpdate` and the writes, but a `ForShare` still passes, and then makes the write wait: a transaction that will write the row must read it with `ForUpdate`.
- **Identity keys.** SQL Server refuses a chosen value for an identity column: `await users.InsertIdentityAsync(user)` of `Zenze.Orm.SqlServer` writes it.
- **Many rows.** `await users.BulkCopyAsync(list)` of `Zenze.Orm.SqlServer.MicrosoftDataSqlClient` loads them with `SqlBulkCopy`, checking the constraints and running the triggers.
- **Only here.** `SqlServerExpressions.StringAgg("u.name", ", ").OrderBy("u.name")` and the table hints `TableHint.Index("ix_users")`, `ForceSeek()` and `NoLock()`, added with `AddTableHint`.
- **Averages and subqueries.** `Avg` of an integer column gives an integer: convert the column first (`SqlExpression.Cast("o.qty", SqlDataType.Decimal)`). A subquery cannot have its own WITH: add the common table expression to the outer query.
- **Types.** `geography`, `geometry`, `hierarchyid` and `sql_variant` columns have no .NET type in Zenze: leave them out with `--exclude-column`, or their table with `--exclude-table` (see [the scaffold command](scaffold.md)).

**What is refused.** Most constructs a database cannot run are refused when the query is built, with a message that says what to use instead (e.g. `GROUPING SETS` on MariaDB). The functions of a database package (e.g. `JsonExtract`, `GroupConcat`) are written as they are: use them only on their database.

## Another driver

Only the packages named after a driver depend on it. To use another ADO.NET driver, or a wrapper of yours, add the package of the dialect and register the data source with `AddZenze` (`AddKeyedZenze` for more databases):

```csharp
// Program.cs: Zenze on the data source of another driver (MyDriverFactory is its DbProviderFactory)
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
DatabaseTarget target = new("Server=localhost;Database=shop;User ID=app;Password=...", null);
builder.Services.AddZenze(
    MySqlDialect.Instance,
    (provider, connectionString) => MyDriverFactory.Instance.CreateDataSource(connectionString),
    provider => target);
builder.AddZenzeOrm();
```

Outside dependency injection, `new QuerySession(dataSource, MySqlDialect.Instance)` accepts any `DbDataSource`.
