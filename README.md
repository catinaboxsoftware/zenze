<h1 align="center"><img src="https://raw.githubusercontent.com/catinaboxsoftware/zenze/main/assets/header.jpg" alt="Zenze: ADO.NET helper, query builder, micro ORM" width="640"></h1>

**English** · [Italiano](https://github.com/catinaboxsoftware/zenze/blob/main/README.it.md)

[![CI](https://img.shields.io/github/actions/workflow/status/catinaboxsoftware/zenze/ci.yml?branch=main&logo=github&label=CI)](https://github.com/catinaboxsoftware/zenze/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/Zenze.Orm?logo=nuget&label=NuGet)](https://www.nuget.org/packages/Zenze.Orm)
[![License MIT](https://img.shields.io/badge/license-MIT-blue)](https://github.com/catinaboxsoftware/zenze/blob/main/LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Databases](https://img.shields.io/badge/databases-MySQL%20%C2%B7%20MariaDB%20%C2%B7%20PostgreSQL%20%C2%B7%20SQLite%20%C2%B7%20SQL%20Server-informational)](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md#databases-and-dialects)

Zenze is a fast, database-first, type-safe micro-ORM for .NET. It lets you write the queries you would write by hand, with a familiar SQL-shaped syntax, without the limits of ORM abstractions, and with the safety of compile-time errors on tables, columns and the types of their values.

It is made of a fluent, parametrized **query builder** that writes the SQL you would write by hand, and a **micro-ORM** whose classes are generated from your database schema. It is built to be friendly to DBAs: every query is predictable, readable in the logs and tagged with the code that ran it.

It supports **MySQL**, **MariaDB**, **PostgreSQL**, **SQLite** and **SQL Server**, on .NET 10.

## Getting started

### 1. Install the tool and generate the code

The `zenze` tool reads the schema of your database and generates, for every table, an entity, a table map and a crudder.

```bash
dotnet tool install --global Zenze.Tool
```

Pass the connection string in the `ZENZE_CONNECTION` environment variable, which keeps the password out of the shell history:

```bash
export ZENZE_CONNECTION="Server=localhost;Database=shop;User ID=app;Password=..."
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --singularize
```

The tool prints the entity name chosen for each table, to check on the first run:

```
Database shop: 4 tables
  orders -> Order
  order_items -> OrderItem
  sessions -> Session
  users -> User
20 files written, 0 deleted in /src/Shop/Data/Shop
```

### 2. Add the package of your database

```bash
dotnet add package Zenze.Providers.MySql.MySqlConnector         # MySQL, with MySqlConnector
dotnet add package Zenze.Providers.MariaDb.MySqlConnector       # MariaDB, with MySqlConnector
dotnet add package Zenze.Providers.PostgreSql.Npgsql            # PostgreSQL, with Npgsql
dotnet add package Zenze.Providers.Sqlite.MicrosoftDataSqlite   # SQLite, with Microsoft.Data.Sqlite
dotnet add package Zenze.Providers.SqlServer.MicrosoftDataSqlClient   # SQL Server, with Microsoft.Data.SqlClient
```

Each package brings the driver, the dialect and the query builder (`Zenze.Ado`, `Zenze.Queries`). To use another ADO.NET driver, add only the package of the dialect: see [Another driver](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md#another-driver). For the generated entities and crudders add the ORM too:

```bash
dotnet add package Zenze.Orm
```

### 3. Register Zenze

In `Program.cs`, with the name of a connection string of `ConnectionStrings`:

```csharp
// Program.cs
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// the database of the connection string "Shop" (or AddZenzeMariaDb, AddZenzePostgreSql, AddZenzeSqlite, AddZenzeSqlServer):
// - a QuerySession for each request, created the first time a service asks for it;
//   its connection opens on first use (a query or a transaction) and closes at the end of the request
// - the data source of the driver, one for each connection string, kept for the whole application
//   (it logs through the logger factory of the application, except on SQLite and SQL Server)
builder.AddZenzeMySql("Shop")
    // the CrudderFactory of each request, on that session, with the hooks registered;
    // leave it out to use only the query builder
    .AddZenzeOrm();
```

```json
{ "ConnectionStrings": { "Shop": "Server=localhost;Database=shop;User ID=app;Password=..." } }
```

The services of the application receive the session and the factory by injection (see [The basics](#4-the-basics)). Do not keep them in a singleton: they live for their request, and the session is closed at its end. More databases in one application: see [More databases: keys](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/schemas-and-tenants.md#more-databases-keys); schemas, servers and tenants: see [More databases, schemas and tenants](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/schemas-and-tenants.md#more-databases-schemas-and-tenants).

### 4. The basics

Inject the `CrudderFactory` and create a crudder where you need it:

```csharp
// a service of the application: the CrudderFactory of the request comes from dependency injection
public sealed class UserService(CrudderFactory crudders)
{
    // reads a user by primary key
    public async Task<User?> GetAsync(int id) => await crudders.Create<UserCrudder>().SelectByPrimaryKeyAsync(id);

    // inserts a user and returns the key generated by the database
    public async Task<int> CreateAsync(string email)
    {
        User user = new() { Email = email };
        await crudders.Create<UserCrudder>().InsertAsync(user);
        return user.Id;   // the generated key, read back
    }

    // changes one column: the UPDATE writes only that one
    public async Task RenameAsync(int id, string name)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        User user = await users.SelectByPrimaryKeyAsync(id) ?? throw new KeyNotFoundException();
        user.Name = name;
        await users.UpdateAsync(user);   // UPDATE users SET name = @p0 WHERE id = @p1
    }

    // reads the users that match a condition
    public async Task<List<User>> GetItalianAsync()
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        return await users.SelectWhereAsync(users.Table.Country.EqualTo("IT"));
    }
}
```

More writes in one transaction (see [Sessions and transactions](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/sessions-and-transactions.md#sessions-and-transactions)):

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

A query written with the query builder, read into the DTO you need:

```csharp
// a DTO with only the columns the page needs
public sealed record OrderRow(int Id, decimal Total, string Customer);

public sealed class OrderReports(QuerySession session)
{
    // the last 20 paid orders, with the email of their customer
    public async Task<List<OrderRow>> GetLatestPaidAsync()
    {
        OrderTableMap o = new("o");
        UserTableMap u = new("u");

        SelectQuery query = Query
            .Select(o.Id, o.Total, u.Email.As("customer"))
            .From(o)
            .InnerJoin(u, u.Id, o.UserId)
            .Where(o.Status.EqualTo("paid"))
            .OrderBy(o.CreatedAt, SortDirection.Descending)
            .Limit(20);

        // each row is read into the DTO, matching the columns by name
        return await session.GetRowsAsync<OrderRow>(query);
    }
}
```

```sql
SELECT `o`.`id`, `o`.`total`, `u`.`email` AS `customer` FROM `orders` AS `o`
INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id`
WHERE `o`.`status` = @p0 ORDER BY `o`.`created_at` DESC LIMIT 20
```

The columns can move without breaking the reading. For full control, or with Native AOT, write the function that reads each row yourself: `GetRowsAsync(query, reader => new OrderRow(...))` (see [The parts of Zenze](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-zenze.md)).

A search with optional filters, where the query depends on the request:

```csharp
// the filters of a search page, each one optional
public sealed record OrderFilter(string? Email, decimal? MinTotal, IReadOnlyList<string>? Statuses);

// an order without a customer has a null Customer, because the join is a LEFT JOIN
public sealed record FoundOrder(int Id, decimal Total, string? Customer);

public sealed class OrderSearch(QuerySession session)
{
    public async Task<List<FoundOrder>> SearchAsync(OrderFilter filter, int page)
    {
        OrderTableMap o = new("o");
        UserTableMap u = new("u");

        // the conditions are added only for the filters given
        PredicateCollection where = new();
        if (filter.Email != null)
        {
            where.AddLike(u.Email, $"%{LikePattern.Escape(filter.Email, '\\')}%", '\\');
        }
        if (filter.MinTotal is { } minTotal)
        {
            where.AddComparison(o.Total, minTotal, Operator.GreaterThanOrEqual);
        }
        if (filter.Statuses != null)
        {
            where.AddComparison(o.Status, filter.Statuses, Operator.In);   // an empty list finds no rows, instead of writing an invalid IN ()
        }

        SelectQuery query = Query
            .Select(o.Id, o.Total, u.Email.As("customer"))
            .From(o)
            .LeftJoin(u, u.Id, o.UserId)
            .Where(where)   // without conditions no WHERE is written
            .OrderBy(o.Id)
            .Limit(50)
            .Offset(page * 50);
        return await session.GetRowsAsync<FoundOrder>(query);
    }
}
```

Subqueries, common table expressions, window functions and upserts are in [the query API](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/query-api-select.md).

## How fast it is

Reading and writing on PostgreSQL, with the time and the memory of each operation; in bold the results within 5% of the fastest:

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| One row by key | 52.4 µs · 9.2 KB | **48.7 µs** · 3.5 KB | **47.5 µs** · 2.5 KB | 52.5 µs · 4.8 KB | 74.4 µs · 58.1 KB |
| 100 rows | **79.2 µs** · 33.5 KB | **77.6 µs** · 35.0 KB | **76.2 µs** · 22.6 KB | 89.0 µs · 43.0 KB | 115 µs · 98.5 KB |
| 10,000 rows | **2.63 ms** · 2.6 MB | 3.17 ms · 3.2 MB | **2.61 ms** · 2.1 MB | 3.42 ms · 3.9 MB | 3.49 ms · 4.0 MB |
| Insert | 57.0 µs · 13.4 KB | 54.9 µs · 3.3 KB | **51.2 µs** · 2.7 KB | 58.2 µs · 15.1 KB | 78.5 µs · 65.0 KB |
| Update | 103 µs · 20.5 KB | **86.3 µs** · 5.2 KB | **84.7 µs** · 4.2 KB | 100 µs · 16.1 KB | 121 µs · 68.8 KB |

Zenze reads about as fast as Dapper and plain ADO.NET, and writes a little slower because it reads the row back, with its key and defaults. *EF Core tuned* uses pooled contexts and compiled queries. One machine and a short run: see [Performance](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/performance.md) for the other databases, the method and how to run it yourself.

---

## Roadmap

- **1.0**: a review of the whole public API, then only use in real applications until it needs no changes.
- **After 1.0**: Zenze is complete by choice. Fixes, updated packages, new versions of .NET and of the databases; what the community asks for is considered case by case.
- **Not planned**: LINQ, lazy loading and navigation properties. In Zenze you write the SQL and you can read it.

---

## Documentation

- [Changelog](https://github.com/catinaboxsoftware/zenze/blob/main/CHANGELOG.md)
- [Guide for AI assistants](https://github.com/catinaboxsoftware/zenze/blob/main/llms.txt), also printed by `zenze guide`
- [The parts of Zenze: Ado, Queries and Orm](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-zenze.md)
- [The parts of the Orm: Entity, TableMap and Crudder](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-the-orm.md)
- [Sessions and transactions](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/sessions-and-transactions.md)
- [More databases, schemas and tenants](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/schemas-and-tenants.md)
- [Hooks](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/hooks.md)
- [Migrations](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/migrations.md)
- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [Zenze, EF Core and Dapper](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/comparison.md)
- [Performance](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/performance.md)
- [From EF Core to Zenze](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/from-ef-core.md)
- [From Dapper to Zenze](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/from-dapper.md)
- [Deep dive: the scaffold command](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/scaffold.md)
- [The query API: the basics](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/query-api-basics.md)
- [The query API: SELECT, conditions and joins](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/query-api-select.md)
- [The query API: expressions, windows, grouping and CTE](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/query-api-expressions.md)
- [The query API: INSERT, UPDATE, DELETE and locks](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/query-api-writes.md)
