# Più database, schemi e tenant

[English](../en/schemas-and-tenants.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

## Lo schema di una tabella

Una table map può avere uno schema: il database su MySQL e MariaDB, lo schema su PostgreSQL e SQL Server, il database collegato su SQLite. Segue l'alias nelle mappe, nelle factory e nei crudder (`new OrderTableMap("o", "shop")`, `crudders.Create<OrderCrudder>("o", "shop")`); senza schema la tabella viene scritta senza prefisso e si usa il database della connessione.

```csharp
public sealed class TenantOrders(CrudderFactory crudders)
{
    public async Task<List<Order>> GetPaidAsync()
    {
        // una mappa in uno schema: `tenant_foo_0042`.`orders` AS `o`
        OrderTableMap o = new("o", "tenant_foo_0042");
        // lo stesso con la factory statica, senza alias
        OrderTableMap archive = new TableMapFactory().Create<OrderTableMap>(null, "archive_2024");
        // un crudder su una tabella di quello schema
        OrderCrudder orders = crudders.Create<OrderCrudder>("o", "tenant_foo_0042");
        return await orders.SelectWhereAsync(orders.Table.Status.EqualTo("paid"));
    }
}
```

Le tabelle di schemi diversi sulla stessa connessione si possono unire in una query e scrivere in una transazione. Su PostgreSQL i cast delle enumerazioni e dei domini della tabella seguono il suo schema (`CAST(@p0 AS "tenant_foo_0042".order_status)`), così lo stesso codice generato funziona su ogni schema con la stessa struttura.

PostgreSQL non esegue query tra database: due database sono due connessioni (vedi sotto). Su MySQL e MariaDB schema e database sono la stessa cosa. Su SQLite uno schema è un file di database collegato alla connessione (`ATTACH DATABASE 'archive.db' AS archive`): esiste solo sulla connessione che l'ha collegato, e resta collegato quando la connessione torna nel pool: collegalo sulla sessione solo se `pragma_database_list` non lo elenca già, oppure usa un file per tenant, ognuno con la sua stringa di connessione.

## Un crudder su una mappa creata prima

Per costruire le condizioni di una query complessa con le mappe e poi leggerne le entity con un crudder sulla stessa mappa, crea il crudder con `Create<TCrudder, TTableMap>(mappa)`, scrivendo i due tipi: usa proprio quella mappa, con il suo alias e il suo schema. Compilano solo i crudder di quel tipo di mappa.

```csharp
public sealed class TenantReports(CrudderFactory crudders)
{
    // gli ordini pagati dei clienti italiani: prima le condizioni sulle mappe, poi un crudder legge gli ordini sulla stessa mappa
    public async Task<List<Order>> GetPaidInItalyAsync()
    {
        OrderTableMap o = crudders.TableMapFactory.Create<OrderTableMap>("o");           // schema di default della factory
        UserTableMap u = crudders.TableMapFactory.Create<UserTableMap>("u", "common");   // un altro schema
        PredicateCollection where = o.Status.EqualTo("paid").AddAnd(u.Country.EqualTo("IT"));

        OrderCrudder orders = crudders.Create<OrderCrudder, OrderTableMap>(o);
        orders.JoinTableMap(u, o.UserId, u.Id);
        return await orders.SelectWhereAsync(where);
    }
}
```

## Più database: le chiavi

Un'applicazione con un solo database lo registra senza chiave, e i suoi servizi chiedono `QuerySession` e `CrudderFactory`. Con più database, ognuno viene registrato con una **chiave**: un nome che scegli tu, ad esempio `"analytics"`. Un servizio chiede poi la sessione o la factory di un database con la sua chiave, con l'attributo `[FromKeyedServices(key)]` della dependency injection di .NET (i *keyed service* di .NET 8).

La registrazione: un database senza chiave e due con una chiave, ognuno sulla sua stringa di connessione.

```csharp
// Program.cs
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// il database principale, senza chiave: i servizi chiedono QuerySession e CrudderFactory
builder.AddZenzeMySql("Shop");                                         // ConnectionStrings:Shop

// altri due database, ognuno con la sua chiave
builder.AddKeyedZenzeMariaDb("common", "ServerA", schema: "common");   // chiave "common": ConnectionStrings:ServerA, schema common
builder.AddKeyedZenzePostgreSql("analytics", "Analytics");             // chiave "analytics": ConnectionStrings:Analytics

// le factory dei crudder, una volta per tutti i database: quello senza chiave e quelli con una chiave
builder.AddZenzeOrm();
```

L'uso: un servizio ottiene il database senza chiave chiedendone il tipo, e un database con una chiave aggiungendo l'attributo con quella chiave.

```csharp
// un servizio che legge dal database principale e da quello "analytics"
public sealed class ReportService(
    CrudderFactory shop,                                                       // i crudder del database senza chiave
    [FromKeyedServices("analytics")] CrudderFactory analytics,                 // i crudder del database "analytics"
    [FromKeyedServices("analytics")] QuerySession analyticsSession)            // la sua sessione, per le query scritte a codice
{
    // gli utenti del database principale
    public Task<long> CountShopUsersAsync() => shop.Create<UserCrudder>().CountAsync();

    // gli utenti del database "analytics"
    public Task<long> CountAnalyticsUsersAsync() => analytics.Create<UserCrudder>().CountAsync();

    // una query sul database "analytics"
    public Task<long> CountSessionsAsync() => analyticsSession.GetScalarAsync<long>(Query.Select(SqlExpression.Count()).From("sessions"));
}
```

Una chiave non registrata, o un servizio senza attributo quando nessun database è registrato senza chiave, è un errore quando il servizio viene creato (in Development, anche già all'avvio). I database sulla stessa stringa di connessione con lo stesso provider, con o senza chiave, condividono la data source e, in una richiesta, la sessione: i loro crudder possono unire le rispettive tabelle in una query e scrivere in una transazione. Quando le chiavi non si conoscono in anticipo, ad esempio una per ogni cliente, registrale tutte con `KeyedService.AnyKey` (vedi sotto).

## Tenant: un database per cliente

**Il tenant scelto per ogni scope**, ad esempio dall'host della richiesta: registra una funzione che restituisce la stringa di connessione e lo schema dello scope. Viene eseguita al massimo una volta per scope, se riesce, la prima volta che serve la sessione (o il `DatabaseTarget`); i servizi iniettano la `CrudderFactory` senza chiave.

```csharp
// Program.cs: il database di ogni richiesta, scelto dal suo host
// TenantDirectory: un servizio della tua applicazione che dà la stringa di connessione e lo schema di un host
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpContextAccessor();
builder.AddZenzeMariaDb(provider =>
{
    string host = provider.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request.Host.Host ?? throw new InvalidOperationException("No request");
    return provider.GetRequiredService<TenantDirectory>().GetTarget(host);   // new DatabaseTarget(connectionString, schema)
}).AddZenzeOrm();
```

Un job in background imposta il tenant del suo scope (ad esempio in un servizio scoped letto dalla funzione) prima di chiedere la factory.

**I tenant scelti a runtime per chiave**, ad esempio un database `common` e i database `tenant_foo_XXXX` e `tenant_bar_XXXX`, anche su più server: registra ogni chiave con `KeyedService.AnyKey` e una funzione che risolve una chiave nel suo server e nel suo schema.

```csharp
// Program.cs: ogni chiave viene risolta a runtime nel suo server e nel suo schema
// TenantDirectory: un servizio della tua applicazione, ad esempio
//   GetTarget("common")          -> new DatabaseTarget(stringa di connessione del server A, "common")
//   GetTarget("tenant_foo_0042") -> new DatabaseTarget(stringa di connessione del server B, "tenant_foo_0042")
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddKeyedZenzeMariaDb(KeyedService.AnyKey, (provider, key) => provider.GetRequiredService<TenantDirectory>().GetTarget($"{key}")).AddZenzeOrm();

// un servizio che lavora sul database di un tenant scelto a runtime
public sealed class InvoiceService(IServiceProvider services)
{
    public async Task<List<Order>> GetOrdersAsync(string tenant)
    {
        CrudderFactory crudders = services.GetRequiredKeyedService<CrudderFactory>(tenant);
        return await crudders.Create<OrderCrudder>("o").SelectAllAsync();   // ad esempio per "tenant_foo_0042": `tenant_foo_0042`.`orders` AS `o`
    }
}
```

Le chiavi dovrebbero nominare i database, e la funzione dovrebbe dare la stessa stringa di connessione ai database dello stesso server: così condividono un solo pool di connessioni e, in uno scope, una sola sessione, e `common` e un tenant sullo stesso server si possono unire in una query. I database su server diversi sono connessioni diverse: niente join e niente transazione tra loro.

Per nominare i tenant in un posto solo, aggiungi i tuoi membri alla factory con un'estensione C#:

```csharp
// i tuoi membri sulla factory, per nominare gli schemi dei tenant in un posto solo
public static class TenantSchemas
{
    public static string Foo(string code) => $"tenant_foo_{code}";

    extension(CrudderFactory crudders)
    {
        public TCrudder CreateTenantFoo<TCrudder>(string code, string? alias = null) where TCrudder : ICrudder<TCrudder> => crudders.Create<TCrudder>(alias, Foo(code));
    }
}

// nell'uso: crudders.CreateTenantFoo<OrderCrudder>("0042") lavora su `tenant_foo_0042`.`orders`
```

## Scaffolding di più schemi

Esegui lo scaffold una volta per ogni struttura, ognuna nella sua directory e nel suo namespace (ad esempio `Data/Common` con `Shop.Data.Common`, `Data/TenantFoo` con `Shop.Data.TenantFoo`). I database con la stessa struttura, come i tenant, richiedono un solo scaffold, da uno qualsiasi di loro: lo schema si sceglie a runtime.
