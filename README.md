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

        // each row is read into the DTO by a function, by column position
        return await session.GetRowsAsync(query, reader => new OrderRow(reader.GetInt32(0), reader.GetDecimal(1), reader.GetString(2)));
    }
}
```

```sql
SELECT `o`.`id`, `o`.`total`, `u`.`email` AS `customer` FROM `orders` AS `o`
INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id`
WHERE `o`.`status` = @p0 ORDER BY `o`.`created_at` DESC LIMIT 20
```

---

## Documentation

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
