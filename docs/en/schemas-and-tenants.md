# More databases, schemas and tenants

**English** · [Italiano](../it/schemas-and-tenants.md)

[← Zenze](../../README.md) · [Documentation](README.md)

## The schema of a table

A table map can have a schema: the database on MySQL and MariaDB, the schema on PostgreSQL and SQL Server, the attached database on SQLite. It follows the alias in the maps, the factories and the crudders (`new OrderTableMap("o", "shop")`, `crudders.Create<OrderCrudder>("o", "shop")`); without it the table is written without prefix and the database of the connection is used.

```csharp
public sealed class TenantOrders(CrudderFactory crudders)
{
    public async Task<List<Order>> GetPaidAsync()
    {
        // a map in a schema: `tenant_foo_0042`.`orders` AS `o`
        OrderTableMap o = new("o", "tenant_foo_0042");
        // the same with the static factory, without alias
        OrderTableMap archive = new TableMapFactory().Create<OrderTableMap>(null, "archive_2024");
        // a crudder on a table of that schema
        OrderCrudder orders = crudders.Create<OrderCrudder>("o", "tenant_foo_0042");
        return await orders.SelectWhereAsync(orders.Table.Status.EqualTo("paid"));
    }
}
```

Tables of different schemas on the same connection can be joined in one query and written in one transaction. On PostgreSQL the casts of the enumerations and domains of the table follow its schema (`CAST(@p0 AS "tenant_foo_0042".order_status)`), so the same generated code works on every schema with the same structure.

PostgreSQL does not run queries across databases: two databases are two connections (see below). On MySQL and MariaDB a schema and a database are the same thing. On SQLite a schema is a database file attached to the connection (`ATTACH DATABASE 'archive.db' AS archive`): it exists only on the connection that attached it, and stays attached when the connection goes back to the pool: attach it on the session only when `pragma_database_list` does not list it yet, or use one file per tenant, each with its connection string.

## A crudder on a map created before

To build the conditions of a complex query with maps and then read its entities with a crudder on the same map, create the crudder with `Create<TCrudder, TTableMap>(map)`, writing both types: it uses that map, with its alias and schema. Only the crudders of that map type compile.

```csharp
public sealed class TenantReports(CrudderFactory crudders)
{
    // the paid orders of Italian customers: the conditions are built on the maps first, then a crudder reads the orders on the same map
    public async Task<List<Order>> GetPaidInItalyAsync()
    {
        OrderTableMap o = crudders.TableMapFactory.Create<OrderTableMap>("o");           // default schema of the factory
        UserTableMap u = crudders.TableMapFactory.Create<UserTableMap>("u", "common");   // another schema
        PredicateCollection where = o.Status.EqualTo("paid").AddAnd(u.Country.EqualTo("IT"));

        OrderCrudder orders = crudders.Create<OrderCrudder, OrderTableMap>(o);
        orders.JoinTableMap(u, o.UserId, u.Id);
        return await orders.SelectWhereAsync(where);
    }
}
```

## More databases: keys

An application with one database registers it without a key, and its services ask for `QuerySession` and `CrudderFactory`. With more databases, each one is registered with a **key**: a name you choose, e.g. `"analytics"`. A service then asks for the session or the factory of a database by its key, with the `[FromKeyedServices(key)]` attribute of .NET dependency injection (the *keyed services* of .NET 8).

The registration: one database without a key and two with a key, each on its connection string.

```csharp
// Program.cs
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// the main database, without a key: the services ask for QuerySession and CrudderFactory
builder.AddZenzeMySql("Shop");                                         // ConnectionStrings:Shop

// two more databases, each with its key
builder.AddKeyedZenzeMariaDb("common", "ServerA", schema: "common");   // key "common": ConnectionStrings:ServerA, schema common
builder.AddKeyedZenzePostgreSql("analytics", "Analytics");             // key "analytics": ConnectionStrings:Analytics

// the crudder factories, once for every database: the one without a key and the ones with a key
builder.AddZenzeOrm();
```

The use: a service gets the database without a key by asking for its type, and a database with a key by adding the attribute with that key.

```csharp
// a service that reads from the main database and from the "analytics" one
public sealed class ReportService(
    CrudderFactory shop,                                                       // the crudders of the database without a key
    [FromKeyedServices("analytics")] CrudderFactory analytics,                 // the crudders of the "analytics" database
    [FromKeyedServices("analytics")] QuerySession analyticsSession)            // its session, for the queries written in code
{
    // the users of the main database
    public Task<long> CountShopUsersAsync() => shop.Create<UserCrudder>().CountAsync();

    // the users of the "analytics" database
    public Task<long> CountAnalyticsUsersAsync() => analytics.Create<UserCrudder>().CountAsync();

    // a query on the "analytics" database
    public Task<long> CountSessionsAsync() => analyticsSession.GetScalarAsync<long>(Query.Select(SqlExpression.Count()).From("sessions"));
}
```

A key that was not registered, or a service without the attribute when no database is registered without a key, is an error when the service is created (in Development, possibly already at startup). The databases on the same connection string with the same provider, with or without a key, share the data source and, in a request, the session: their crudders can join each other's tables in one query and write in one transaction. When the keys are not known in advance, e.g. one for each customer, register them all with `KeyedService.AnyKey` (see below).

## Tenants: a database for each customer

**The tenant chosen for each scope**, e.g. from the host of the request: register a function that returns the connection string and the schema of the scope. It runs at most once for each scope when it succeeds, the first time the session (or the `DatabaseTarget`) is needed; the services inject the `CrudderFactory` without key.

```csharp
// Program.cs: the database of each request, chosen from its host
// TenantDirectory: a service of your application that gives the connection string and the schema of a host
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpContextAccessor();
builder.AddZenzeMariaDb(provider =>
{
    string host = provider.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request.Host.Host ?? throw new InvalidOperationException("No request");
    return provider.GetRequiredService<TenantDirectory>().GetTarget(host);   // new DatabaseTarget(connectionString, schema)
}).AddZenzeOrm();
```

A background job sets the tenant of its scope (e.g. a scoped service read by the function) before asking for the factory.

**Tenants chosen at runtime by key**, e.g. a database `common` and the databases `tenant_foo_XXXX` and `tenant_bar_XXXX`, also on more servers: register every key with `KeyedService.AnyKey` and a function that resolves a key to its server and schema.

```csharp
// Program.cs: every key is resolved at runtime to its server and schema
// TenantDirectory: a service of your application, e.g.
//   GetTarget("common")          -> new DatabaseTarget(connection string of server A, "common")
//   GetTarget("tenant_foo_0042") -> new DatabaseTarget(connection string of server B, "tenant_foo_0042")
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddKeyedZenzeMariaDb(KeyedService.AnyKey, (provider, key) => provider.GetRequiredService<TenantDirectory>().GetTarget($"{key}")).AddZenzeOrm();

// a service that works on the database of a tenant chosen at runtime
public sealed class InvoiceService(IServiceProvider services)
{
    public async Task<List<Order>> GetOrdersAsync(string tenant)
    {
        CrudderFactory crudders = services.GetRequiredKeyedService<CrudderFactory>(tenant);
        return await crudders.Create<OrderCrudder>("o").SelectAllAsync();   // e.g. for "tenant_foo_0042": `tenant_foo_0042`.`orders` AS `o`
    }
}
```

The keys should name the databases, and the function should give the same connection string to the databases of the same server: they then share one pool of connections and, in a scope, one session, so `common` and a tenant on the same server can be joined in one query. Databases on different servers are different connections: no joins and no transaction across them.

To name the tenants in one place, add your own members to the factory with a C# extension:

```csharp
// your own members on the factory, to name the schemas of the tenants in one place
public static class TenantSchemas
{
    public static string Foo(string code) => $"tenant_foo_{code}";

    extension(CrudderFactory crudders)
    {
        public TCrudder CreateTenantFoo<TCrudder>(string code, string? alias = null) where TCrudder : ICrudder<TCrudder> => crudders.Create<TCrudder>(alias, Foo(code));
    }
}

// in use: crudders.CreateTenantFoo<OrderCrudder>("0042") works on `tenant_foo_0042`.`orders`
```

## Scaffolding more schemas

Run the scaffold once for each structure, each in its own directory and namespace (e.g. `Data/Common` with `Shop.Data.Common`, `Data/TenantFoo` with `Shop.Data.TenantFoo`). Databases with the same structure, such as the tenants, need one scaffold, from any of them: the schema is chosen at runtime.
