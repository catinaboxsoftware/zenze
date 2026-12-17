<h1 align="center"><img src="assets/header.jpg" alt="Zenze: ADO.NET helper, query builder, micro ORM" width="640"></h1>

[English](README.md) · **Italiano**

[![CI](https://img.shields.io/github/actions/workflow/status/catinaboxsoftware/zenze/ci.yml?branch=main&logo=github&label=CI)](https://github.com/catinaboxsoftware/zenze/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/Zenze.Orm?logo=nuget&label=NuGet)](https://www.nuget.org/packages/Zenze.Orm)
[![License MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Databases](https://img.shields.io/badge/databases-MySQL%20%C2%B7%20MariaDB%20%C2%B7%20PostgreSQL%20%C2%B7%20SQLite%20%C2%B7%20SQL%20Server-informational)](docs/it/databases-and-dialects.md#database-e-dialetti)

Zenze è un micro-ORM veloce e type-safe per .NET che parte dal database. Ti permette di scrivere le query che scriveresti a mano, con una sintassi familiare vicina all'SQL, senza i limiti delle astrazioni degli ORM e con la sicurezza degli errori a compile time su tabelle, colonne e tipi dei loro valori.

È fatta di un **query builder** fluente e parametrizzato, che scrive l'SQL che scriveresti a mano, e di un **micro-ORM** le cui classi sono generate dallo schema del database. È pensata per piacere ai DBA: ogni query è prevedibile, leggibile nei log e marcata con il codice che l'ha eseguita.

Supporta **MySQL**, **MariaDB**, **PostgreSQL**, **SQLite** e **SQL Server**, su .NET 10.

## Per iniziare

### 1. Installa lo strumento e genera il codice

Lo strumento `zenze` legge lo schema del database e genera, per ogni tabella, una entity, una table map e un crudder.

```bash
dotnet tool install --global Zenze.Tool
```

Passa la stringa di connessione nella variabile d'ambiente `ZENZE_CONNECTION`, così la password resta fuori dalla cronologia della shell:

```bash
export ZENZE_CONNECTION="Server=localhost;Database=shop;User ID=app;Password=..."
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --singularize
```

Lo strumento stampa il nome di entity scelto per ogni tabella, da controllare alla prima esecuzione:

```
Database shop: 4 tables
  orders -> Order
  order_items -> OrderItem
  sessions -> Session
  users -> User
20 files written, 0 deleted in /src/Shop/Data/Shop
```

### 2. Aggiungi il pacchetto del tuo database

```bash
dotnet add package Zenze.Providers.MySql.MySqlConnector         # MySQL, con MySqlConnector
dotnet add package Zenze.Providers.MariaDb.MySqlConnector       # MariaDB, con MySqlConnector
dotnet add package Zenze.Providers.PostgreSql.Npgsql            # PostgreSQL, con Npgsql
dotnet add package Zenze.Providers.Sqlite.MicrosoftDataSqlite   # SQLite, con Microsoft.Data.Sqlite
dotnet add package Zenze.Providers.SqlServer.MicrosoftDataSqlClient   # SQL Server, con Microsoft.Data.SqlClient
```

Ogni pacchetto porta con sé il driver, il dialetto e il query builder (`Zenze.Ado`, `Zenze.Queries`). Per usare un altro driver ADO.NET, aggiungi solo il pacchetto del dialetto: vedi [Un altro driver](docs/it/databases-and-dialects.md#un-altro-driver). Per le entity e i crudder generati aggiungi anche l'ORM:

```bash
dotnet add package Zenze.Orm
```

### 3. Registra Zenze

In `Program.cs`, con il nome di una stringa di connessione di `ConnectionStrings`:

```csharp
// Program.cs
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// il database della stringa di connessione "Shop" (oppure AddZenzeMariaDb, AddZenzePostgreSql, AddZenzeSqlite, AddZenzeSqlServer):
// - una QuerySession per ogni richiesta, creata la prima volta che un servizio la chiede;
//   la sua connessione si apre al primo uso (una query o una transazione) e si chiude a fine richiesta
// - la data source del driver, una per stringa di connessione, tenuta per tutta l'applicazione
//   (scrive il log tramite la logger factory dell'applicazione, tranne su SQLite e SQL Server)
builder.AddZenzeMySql("Shop")
    // la CrudderFactory di ogni richiesta, su quella sessione, con gli hook registrati;
    // toglila per usare solo il query builder
    .AddZenzeOrm();
```

```json
{ "ConnectionStrings": { "Shop": "Server=localhost;Database=shop;User ID=app;Password=..." } }
```

I servizi dell'applicazione ricevono la sessione e la factory per iniezione (vedi [Le basi](#4-le-basi)). Non tenerle in un singleton: vivono per la loro richiesta, e la sessione viene chiusa alla sua fine. Più database in un'applicazione: vedi [Più database: le chiavi](docs/it/schemas-and-tenants.md#più-database-le-chiavi); schemi, server e tenant: vedi [Più database, schemi e tenant](docs/it/schemas-and-tenants.md#più-database-schemi-e-tenant).

### 4. Le basi

Inietta la `CrudderFactory` e crea un crudder dove ti serve:

```csharp
// un servizio dell'applicazione: la CrudderFactory della richiesta arriva dalla dependency injection
public sealed class UserService(CrudderFactory crudders)
{
    // legge un utente per chiave primaria
    public async Task<User?> GetAsync(int id) => await crudders.Create<UserCrudder>().SelectByPrimaryKeyAsync(id);

    // inserisce un utente e restituisce la chiave generata dal database
    public async Task<int> CreateAsync(string email)
    {
        User user = new() { Email = email };
        await crudders.Create<UserCrudder>().InsertAsync(user);
        return user.Id;   // la chiave generata, riletta
    }

    // cambia una colonna: l'UPDATE scrive solo quella
    public async Task RenameAsync(int id, string name)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        User user = await users.SelectByPrimaryKeyAsync(id) ?? throw new KeyNotFoundException();
        user.Name = name;
        await users.UpdateAsync(user);   // UPDATE users SET name = @p0 WHERE id = @p1
    }

    // legge gli utenti che rispettano una condizione
    public async Task<List<User>> GetItalianAsync()
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        return await users.SelectWhereAsync(users.Table.Country.EqualTo("IT"));
    }
}
```

Più scritture in una transazione (vedi [Sessioni e transazioni](docs/it/sessions-and-transactions.md#sessioni-e-transazioni)):

```csharp
// un servizio dell'applicazione: la sessione e la CrudderFactory della richiesta arrivano dalla dependency injection
public sealed class OrderService(QuerySession session, CrudderFactory crudders)
{
    // scrive l'ordine e le sue righe insieme, oppure niente se una scrittura fallisce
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

Una query scritta con il query builder, letta nel DTO che ti serve:

```csharp
// un DTO con le sole colonne che servono alla pagina
public sealed record OrderRow(int Id, decimal Total, string Customer);

public sealed class OrderReports(QuerySession session)
{
    // gli ultimi 20 ordini pagati, con l'email del cliente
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

        // ogni riga viene letta nel DTO da una funzione, per posizione della colonna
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

## Documentazione

- [Le parti di Zenze: Ado, Queries e Orm](docs/it/parts-of-zenze.md)
- [Le parti dell'Orm: Entity, TableMap e Crudder](docs/it/parts-of-the-orm.md)
- [Sessioni e transazioni](docs/it/sessions-and-transactions.md)
- [Più database, schemi e tenant](docs/it/schemas-and-tenants.md)
- [Hook](docs/it/hooks.md)
- [Migrazioni](docs/it/migrations.md)
- [Database e dialetti](docs/it/databases-and-dialects.md)
- [Zenze, EF Core e Dapper](docs/it/comparison.md)
- [Prestazioni](docs/it/performance.md)
- [Da EF Core a Zenze](docs/it/from-ef-core.md)
- [Da Dapper a Zenze](docs/it/from-dapper.md)
- [Approfondimento: il comando scaffold](docs/it/scaffold.md)
- [L'API delle query: le basi](docs/it/query-api-basics.md)
- [L'API delle query: SELECT, condizioni e join](docs/it/query-api-select.md)
- [L'API delle query: espressioni, finestre, raggruppamenti e CTE](docs/it/query-api-expressions.md)
- [L'API delle query: INSERT, UPDATE, DELETE e lock](docs/it/query-api-writes.md)
