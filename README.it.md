# Zenze

[English](README.md) · **Italiano**

Zenze è un micro-ORM veloce e type-safe per .NET che parte dal database. Ti permette di scrivere le query che scriveresti a mano, con una sintassi familiare vicina all'SQL, senza i limiti delle astrazioni degli ORM e con la sicurezza degli errori a compile time su tabelle, colonne e tipi dei loro valori.

È fatta di un **query builder** fluente e parametrizzato, che scrive l'SQL che scriveresti a mano, e di un **micro-ORM** le cui classi sono generate dallo schema del database. È pensata per piacere ai DBA: ogni query è prevedibile, leggibile nei log e marcata con il codice che l'ha eseguita.

Supporta **MySQL**, **MariaDB**, **PostgreSQL** e **SQLite**, su .NET 10.

- [Per iniziare](#per-iniziare)
- [Le parti di Zenze: Ado, Queries e Orm](#le-parti-di-zenze-ado-queries-e-orm)
- [Le parti dell'Orm: Entity, TableMap e Crudder](#le-parti-dellorm-entity-tablemap-e-crudder)
- [Sessioni e transazioni](#sessioni-e-transazioni)
- [Più database, schemi e tenant](#più-database-schemi-e-tenant)
- [Hook](#hook)
- [Migrazioni](#migrazioni)
- [Database e dialetti](#database-e-dialetti)
- [Zenze, EF Core e Dapper](#zenze-ef-core-e-dapper)
- [Prestazioni](#prestazioni)
- [Da EF Core a Zenze](#da-ef-core-a-zenze)
- [Da Dapper a Zenze](#da-dapper-a-zenze)
- [Approfondimento: il comando scaffold](#approfondimento-il-comando-scaffold)
- [Relazioni custom](#relazioni-custom)
- [Alias degli schemi](#alias-degli-schemi)
- [Approfondimento: l'API delle query](#approfondimento-lapi-delle-query)

---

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
dotnet add package Zenze.Providers.MySql        # MySQL, con MySqlConnector
dotnet add package Zenze.Providers.MariaDb      # MariaDB, con MySqlConnector
dotnet add package Zenze.Providers.PostgreSql   # PostgreSQL, con Npgsql
dotnet add package Zenze.Providers.Sqlite       # SQLite, con Microsoft.Data.Sqlite
```

Ogni pacchetto porta con sé il driver, il dialetto e il query builder (`Zenze.Ado`, `Zenze.Queries`). Per le entity e i crudder generati aggiungi anche l'ORM:

```bash
dotnet add package Zenze.Orm
```

### 3. Registra Zenze

In `Program.cs`, con il nome di una stringa di connessione di `ConnectionStrings`:

```csharp
// Program.cs
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// il database della stringa di connessione "Shop" (oppure AddZenzeMariaDb, AddZenzePostgreSql, AddZenzeSqlite):
// - una QuerySession per ogni richiesta, creata la prima volta che un servizio la chiede;
//   la sua connessione si apre al primo uso (una query o una transazione) e si chiude a fine richiesta
// - la data source del driver, una per stringa di connessione, tenuta per tutta l'applicazione
//   (scrive il log tramite la logger factory dell'applicazione, tranne su SQLite)
builder.AddZenzeMySql("Shop")
    // la CrudderFactory di ogni richiesta, su quella sessione, con gli hook registrati;
    // toglila per usare solo il query builder
    .AddZenzeOrm();
```

```json
{ "ConnectionStrings": { "Shop": "Server=localhost;Database=shop;User ID=app;Password=..." } }
```

I servizi dell'applicazione ricevono la sessione e la factory per iniezione (vedi [Le basi](#4-le-basi)). Non tenerle in un singleton: vivono per la loro richiesta, e la sessione viene chiusa alla sua fine. Più database in un'applicazione: vedi [Più database: le chiavi](#più-database-le-chiavi); schemi, server e tenant: vedi [Più database, schemi e tenant](#più-database-schemi-e-tenant).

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

Più scritture in una transazione (vedi [Sessioni e transazioni](#sessioni-e-transazioni)):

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

## Le parti di Zenze: Ado, Queries e Orm

Zenze è fatta di tre pacchetti impilati l'uno sull'altro: usa solo la parte che ti serve.

| Pacchetto | Cosa offre |
|---|---|
| **Zenze.Ado** | `IDbSession` / `DbSession`: una connessione e una transazione opzionale per un'unità di lavoro, su qualsiasi driver ADO.NET. Testo SQL con parametri, righe lette con una funzione, scalari, reader, data table e view, batch di comandi, transazioni (`RunInTransactionAsync` si unisce a una transazione esterna). |
| **Zenze.Queries** | Il query builder (`SelectQuery`, `InsertQuery`, `UpdateQuery`, `DeleteQuery`), i dialetti, `QuerySession`, una sessione che esegue anche le query costruite con il suo dialetto, la base delle table map generate (`TableMapBase`, `ColumnMap<T>`) e la registrazione delle sessioni nella dependency injection. |
| **Zenze.Orm** | La base delle entity e dei crudder generati: `EntityBase<TSelf>`, `CrudderBase`, `CrudderFactory`, gli hook e `AddZenzeOrm()` per la dependency injection. |

### Perché usare ciascuna parte

| | **Zenze.Ado** | **Zenze.Queries** | **Zenze.Orm** |
|---|---|---|---|
| Usalo per | eseguire SQL senza il boilerplate di ADO.NET: connessione, comando, parametri, lettura e transazioni in poche righe | costruire query parametrizzate per costruzione, con un'API fluente che segue le clausole dell'SQL | fare il CRUD senza scrivere query |
| Cosa ti toglie | aprire e chiudere connessioni, creare comandi e parametri, ciclare sul reader, gestire commit e rollback | concatenare stringhe SQL, ricordarsi di parametrizzare ogni valore, adattare le differenze tra database | `INSERT`, `UPDATE`, `SELECT` per chiave e rilettura di chiave e default scritti a mano |
| In più | mappatura dei risultati sulle tue classi e sui tuoi record in base al nome delle colonne, con `[ZenzeColumnName]` dove i nomi differiscono | le mappe generate dallo schema controllano nomi di tabelle e colonne e tipi dei dati a compile time, per un SQL più robusto | zero boilerplate scritto a mano: entity, mappe e crudder generati dallo scaffold dal database (database first) |
| Serve | un driver ADO.NET qualsiasi | `Zenze.Ado` e il dialetto del tuo database | `Zenze.Queries` e il codice generato dallo scaffold |
| Scegli questo strato quando | hai già il tuo SQL e vuoi solo meno codice di contorno | vuoi scrivere SQL costruito, sicuro e portabile tra dialetti | vuoi scrivere solo la logica, non le query |

I pacchetti dei database (`Zenze.Providers.MySql`, `Zenze.Providers.MariaDb`, `Zenze.Providers.PostgreSql`, `Zenze.Providers.Sqlite`) aggiungono il dialetto, le funzioni specifiche del database (ad esempio `JSON_EXTRACT`, `GROUP_CONCAT`, gli optimizer hint e i named lock di MySQL) e la registrazione con il driver. Dipendono solo da `Zenze.Queries`: l'ORM è un pacchetto che aggiungi quando lo usi.

I pacchetti delle migrazioni (`Zenze.Migrations.MySql`, `Zenze.Migrations.MariaDb`, `Zenze.Migrations.PostgreSql`, `Zenze.Migrations.Sqlite`) applicano i tuoi script SQL ai database, all'avvio o con `zenze migrate`: vedi [Migrazioni](#migrazioni).

I pacchetti ORM di un database (`Zenze.Orm.MySql`, `Zenze.Orm.PostgreSql`, `Zenze.Orm.Sqlite`) aggiungono al crudder, come metodi di estensione, ciò che ha solo quel database: `UpdateIgnoreAsync`, `UpdateManyIgnoreAsync`, `DeleteIgnoreAsync`, `DeleteManyIgnoreAsync`, `DeleteWhereIgnoreAsync` e `DeleteAllIgnoreAsync` per MySQL e MariaDB (update con `NotSupportedException` su MariaDB), `UpdateIgnoreAsync` e `UpdateManyIgnoreAsync` per SQLite, `BulkCopyAsync` per PostgreSQL. Importa solo il namespace del tuo database: quelli Ignore di MySQL e SQLite hanno gli stessi nomi.

Una sessione si può usare senza l'ORM:

```csharp
// una sessione sulla data source di qualsiasi driver ADO.NET, qui MySqlConnector, senza query builder né ORM
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using DbSession session = new(dataSource);

// testo SQL con parametri, una lista letta con una funzione, uno scalare
await session.ExecuteAsync("UPDATE users SET country = @country WHERE id = @id", new Dictionary<string, object?> { ["@country"] = "IT", ["@id"] = 7 });
List<string> names = await session.GetRowsAsync("SELECT name FROM users ORDER BY name", reader => reader.GetString(0));
long count = await session.GetScalarAsync<long>("SELECT COUNT(*) FROM users");
```

### Righe in oggetti

Senza scrivere la funzione che legge ogni riga, una sessione trasforma le colonne nelle tue classi e nei tuoi record in base al nome:

```csharp
// una sessione sul data source di un driver ADO.NET qualsiasi, qui MySqlConnector, senza query builder e ORM
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using DbSession session = new(dataSource);

// tutte le righe su una classe: le colonne si abbinano alle proprietà per nome, senza distinguere maiuscole e trattini bassi, quindi user_name riempie UserName
List<User> users = await session.GetRowsAsync<User>("SELECT id, user_name, country FROM users ORDER BY id");

// solo la prima riga, con un parametro, su un record costruito con il suo costruttore; l'attributo indica la colonna quando il nome è diverso da quello del parametro
UserSummary? anna = await session.GetRowAsync<UserSummary>("SELECT id, user_name FROM users WHERE id = @id", new Dictionary<string, object?> { ["@id"] = 1 });

// un tipo semplice legge la prima colonna
List<string> countries = await session.GetRowsAsync<string>("SELECT DISTINCT country FROM users ORDER BY country");

public sealed class User
{
    public int Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string? Country { get; set; }
}

public sealed record UserSummary(int Id, [ZenzeColumnName("user_name")] string Name);
```

Su una `QuerySession` gli stessi metodi accettano anche una query del query builder: `await session.GetRowsAsync<User>(new SelectQuery().Select("id", "user_name").From("users"))`.

- **Abbinamento.** Una proprietà con il setter pubblico, o un parametro del costruttore, legge la colonna con il suo nome, senza distinguere maiuscole e trattini bassi. `[ZenzeColumnName("colonna")]` sul membro indica la colonna quando è diversa, e allora il nome del membro non viene usato. Una colonna che non corrisponde a nessun membro viene ignorata, un membro senza colonna tiene il suo valore (quello dell'inizializzatore, o quello dichiarato da un parametro opzionale), e quando due colonne hanno lo stesso nome viene letta la prima.
- **Costruttore.** La classe ha bisogno di un costruttore pubblico: quello senza parametri o, per un record, quello con più parametri. Le colonne che corrispondono ai suoi parametri gli vengono passate, le altre vengono impostate sulle proprietà; due costruttori con lo stesso numero di parametri, e un tipo astratto, vengono rifiutati.
- **Valori.** Un NULL dà il valore predefinito del tipo. I valori vengono convertiti al tipo del membro quando il driver ne dà un altro: numeri tra loro (una frazione letta come intero viene arrotondata o troncata, secondo il driver), una enumerazione dal nome o dal numero, `DateOnly`, `TimeOnly` e `DateTimeOffset` da una data e ora, un GUID da un testo, un booleano da un numero, un testo da qualsiasi cosa. Un intero che non sta nel membro lancia una `OverflowException`.
- **Errori.** Un tipo senza costruttore pubblico, con due membri per una colonna o senza nessun membro per le colonne del risultato lancia una `InvalidOperationException` che dice il motivo. Un risultato senza righe non costruisce nessuna funzione, quindi non lancia nulla.
- **Parametri.** Chiama `GetRowsAsync<T>(sql)` oppure passa i parametri come variabile o con il nome (`parameters: ...`): con un `null` letterale come secondo argomento la chiamata sceglie l'overload che prende la tua funzione di lettura e lancia una `ArgumentNullException`.
- **Prima riga.** `GetRowAsync<T>` restituisce la prima riga e non trasforma le altre, ma il database le manda comunque: aggiungi un `LIMIT` alla query per chiederne una sola.
- **Come funziona.** La funzione che legge le righe viene compilata una sola volta per ogni forma del risultato (nomi e tipi delle colonne) e poi riusata, quindi il costo di costruirla si paga una volta sola. Usa gli expression tree, che Native AOT non supporta: lì scrivi la funzione di lettura.

---

## Le parti dell'Orm: Entity, TableMap e Crudder

Per una tabella `users` Zenze genera una entity, una mappa e un crudder, più le enumerazioni delle sue colonne ENUM, in quattro cartelle e namespace:

```
Data/Shop/
  Entities/           User.cs (tuo)          Generated/User.g.cs
  Enums/              UserEnums.g.cs
  TableMaps/          UserTableMap.g.cs
  Crudders/           UserCrudder.cs (tuo)   Generated/UserCrudder.g.cs
```

Le parti generate (`.g.cs`) vengono sovrascritte a ogni generazione; le parti scritte a mano vengono create una volta, vuote, e non vengono più toccate.

### La Entity

Una classe con una proprietà per colonna, nel namespace `Entities`. Deriva da `EntityBase<TEntity>`, che implementa `IEntity<TEntity>` e centralizza copia, clonazione, idratazione e change tracking con bitmap: `Hydrate(source)` copia i valori salvati e resetta il change tracker; `Hydrate(this)` accetta i valori correnti senza ricopiarli. La classe generata mantiene soltanto metadati delle colonne, proprietà e assegnazioni di copia tipizzate; il crudder chiama direttamente il contratto dell’entity. È **partial**: aggiungi i tuoi membri nel file scritto a mano.

`IEntity<TEntity>` espone `CopyTo`, `Clone`, `Hydrate`, `ClearChangedColumns`, `MarkAllColumnsChanged`, `SetColumnChange`, `IsColumnChanged` e `GetOriginalValue`. `ClearChangedColumns()` accetta i valori correnti come salvati senza ricopiarli; `Hydrate(source)` copia i valori, comprese tutte le componenti della primary key, e poi lo chiama. `CopyTo(destination, includePrimaryKey: false)` conserva per default le chiavi del destinatario; `Clone(includePrimaryKey: false)` mantiene le chiavi della nuova istanza. Passa `true` per copiare anche tutte le componenti della primary key. I valori generati che non appartengono alla chiave vengono copiati in entrambi i casi. `SetColumnChange(column, true)` marca una colonna senza modificarne il valore né inventare un valore originale; `false` azzera soltanto quel flag e il relativo valore originale registrato.

```csharp
// Entities/User.cs: la parte scritta a mano, mai sovrascritta dallo scaffold
namespace Shop.Data.Entities;

public partial class User
{
    public string Initial => Name[..1];
}
```

- **Tracciamento delle modifiche.** Ogni setter segna la sua colonna. Un insert scrive solo le colonne impostate, così le altre prendono il **default del database**; un update scrive solo le colonne modificate. `MarkAllColumnsChanged()` segna tutte le colonne (ad esempio per inserire una copia di una entity letta dal database). Il crudder identifica le colonne tracciate attraverso le mappe; l’entity possiede la corrispondenza fra nome e bit, indipendentemente dall’ordine delle colonne nel crudder o nella mappa.
- **Valori originali.** Dopo una lettura o una scrittura, il setter conserva il valore precedente alla prima modifica; gli hook ricevono il valore vecchio e quello nuovo.
- **Colonne generate** (`AS (...)`): hanno un setter internal; solo il crudder le imposta, con il valore letto dal database.
- **Colonne ENUM**: diventano un'enumerazione in `UserEnums`, nel namespace `Enums` (ad esempio `UserEnums.Status.Active`), con la conversione da e verso il testo salvato nel database.
- **Tipi**: `tinyint(1)` è `bool`, gli interi unsigned sono tipi unsigned (PostgreSQL non li ha: dopo una migrazione una colonna `INT UNSIGNED` diventa `integer` o `bigint`, e lo scaffold del nuovo database genera `int` o `long`), `date` è `DateOnly`, `uuid` è `Guid`; un `char(36)` o `binary(16)` di MySQL o MariaDB è un `Guid` come dice `--guid-policy` (per default solo se indicato con `--guid`).

### La TableMap

La mappa della tabella, usata per scrivere le query: il nome della tabella, un alias opzionale, uno schema opzionale e una `ColumnMap<T>` tipizzata per colonna, con gli stessi nomi delle proprietà della entity. `T` è il tipo .NET della colonna (`ColumnMap<decimal>`, `ColumnMap<string?>` per una colonna che accetta NULL, `ColumnMap<UserEnums.Status>` per una colonna ENUM): le condizioni, `Set` e `Value` su di lei accettano solo valori di quel tipo, e li scrivono come li salva il database (un'enumerazione come il suo testo, un GUID come testo dove la colonna lo salva così, un cast verso un'enumerazione di PostgreSQL).


Le mappe delle colonne contengono anche il comportamento del database usato da `CrudderBase`:

| Flag | Significato |
|---|---|
| `IsPrimaryKey` | La colonna appartiene alla primary key; `ITableMap.PrimaryKey` conserva l’ordine dichiarato delle componenti. |
| `IsGenerated` | La colonna è calcolata dal database e viene omessa da INSERT e UPDATE. |
| `IsAutoIncrement` | Il database assegna un numero incrementale quando la colonna è omessa nell’insert. |
| `IsSetOnInsert` | Il database può fornire un valore all’insert: default, NULL implicito, auto-increment o valore calcolato. |
| `IsUpdatedOnUpdate` | Il database può aggiornare automaticamente il valore tramite un calcolo o `ON UPDATE`. |

Una colonna con `DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP` ha `IsGenerated = false`, `IsSetOnInsert = true` e `IsUpdatedOnUpdate = true`; rimane scrivibile esplicitamente. Le colonne calcolate implicano entrambi i flag sugli effetti, mentre auto-increment implica `IsSetOnInsert`. I default vengono letti dal catalogo del database, compresi quelli dei domini PostgreSQL. Gli effetti dei trigger richiedono metadati espliciti sulle colonne nello schema fornito al generatore.

Il crudder comune filtra le colonne prima di convertirne i valori, mantiene i valori CLR per gli hook e decide le riletture della riga da questi flag. Gli insert normali con tutte le colonne valorizzate e senza valori automatici e gli update normali senza modifiche automatiche accettano i valori scritti senza rilettura; le operazioni Ignore mantengono la rilettura prevista. Gli insert bulk continuano a omettere esplicitamente rilettura e hook. I crudder generati forniscono l’accesso tipizzato alle colonne anziché ripetere queste regole.

```csharp
// una mappa con un alias: le sue colonne vengono scritte con l'alias
UserTableMap u = new("u");   // oppure new TableMapFactory().Create<UserTableMap>("u")
SelectQuery emailsQuery = Query
    .Select(u.Email)
    .From(u);                // SELECT `u`.`email` FROM `users` AS `u`

// una mappa con un alias e uno schema (su MySQL e MariaDB, il database)
UserTableMap c = new("c", "common");
SelectQuery commonQuery = Query
    .Select(c.Email)
    .From(c);                // SELECT `c`.`email` FROM `common`.`users` AS `c`
```

Una mappa è immutabile, quindi può essere condivisa da più query e crudder; per usare la stessa tabella due volte in una query (ad esempio in un self join), crea due mappe con alias diversi.

### Il Crudder

La classe che legge e scrive le righe di una tabella, costruita su `CrudderBase`. Crealo dalla `CrudderFactory`, usalo, buttalo: conserva le join che aggiungi, quindi non è fatto per essere condiviso. Il suo costruttore è privato: un crudder si crea solo da una factory, che gli dà la sessione, gli hook e lo schema di default (`crudders.Create<UserCrudder>()`, oppure `crudders.Create<UserCrudder, UserTableMap>(mappa)` su una mappa creata prima).

Le foreign key generano anche `GetRelated[Tabella]By[Colonna]Async(entity)` sul crudder referente e `GetRelated[Tabella]ListBy[Colonna]Async(entity)` sul crudder referenziato. `[Tabella]` è il nome dell'entity generata; per le chiavi composite, `[Colonna]` concatena i nomi delle proprietà generate nell'ordine della foreign key. Questi metodi restituiscono un'entity o una lista, creano internamente le mappe tramite la table map factory del chiamante e usano la sua sessione e transazione e restituiscono null o una lista vuota senza eseguire query quando il valore di una foreign key diretta è NULL. Vengono generate solo le relazioni fra tabelle incluse nello scaffold; le join restano esplicite.

I metodi `List` accettano anche `where`, `orderBy` e `limit`: `where` e `orderBy` sono funzioni della table map delle righe correlate (`table => new PredicateCollection().AddComparison(table.Status, "open")`, `table => [(table.CreatedAt, SortDirection.Descending)]`), perché il codice generato legge la tabella correlata con un alias. Quando la relazione è uno-a-molti su una sola colonna che non è un'enumerazione, il crudder referenziato ha un secondo metodo con lo stesso nome che accetta `IEnumerable<TEntity>` e restituisce un `ILookup` delle entity correlate per valore della colonna, con una query per ogni blocco di valori distinti, dimensionato sui parametri che il dialetto ammette, invece di una per entity; un'entity senza righe correlate dà un gruppo vuoto.

| Metodo | SQL |
|---|---|
| `SelectByPrimaryKeyAsync(id, lockMode, lockWait)` | `SELECT` delle colonne mappate `WHERE` chiave, `LIMIT 1`, con il lock di riga se richiesto |
| `SelectAllAsync(limit, offset, orderBy, lockMode, lockWait)`, `SelectWhereAsync(where, limit, offset, orderBy, lockMode, lockWait)` | ordinati per chiave primaria, o per le colonne di `orderBy` (`[(table.Name, SortDirection.Descending)]`) e poi per chiave primaria; paginati se vuoi; `lockMode` (`LockMode.Update` o `LockMode.Share`, con `lockWait`) aggiunge `FOR UPDATE` o `FOR SHARE` e richiede una transazione |
| `SelectFirstAsync(orderBy, lockMode, lockWait)`, `SelectFirstWhereAsync(where, orderBy, lockMode, lockWait)` | la prima riga (`LIMIT 1`), nello stesso ordine delle letture sopra, o null |
| `ExistsAsync()`, `ExistsWhereAsync(where)` | `SELECT` della chiave con `LIMIT 1`: se c'è almeno una riga, anche con condizioni |
| `SelectDistinctAllAsync`, `SelectDistinctWhereAsync` | lo stesso con `SELECT DISTINCT` |
| `SelectQueryAsync(query)` | esegue la tua `SelectQuery` e ne legge le righe come entity, trovando le colonne per nome |
| `CountAsync()`, `CountWhereAsync(condition)`, `CountDistinctAsync()`, `CountDistinctWhereAsync(condition)` | `COUNT(*)`, `COUNT(DISTINCT chiave)` |
| `InsertAsync(entity)` | `INSERT` delle colonne impostate, poi rilegge la chiave, i default e le colonne generate (con `RETURNING` dove c'è, altrimenti con `LAST_INSERT_ID()` e una select per chiave, in una transazione) |
| `InsertManyAsync(entities)` | `InsertAsync` per ogni entity, inviati in batch da 500 entity, un round trip ciascuno, quando il driver supporta i batch (altrimenti uno alla volta) |
| `BulkInsertAsync(entities)` | `INSERT` su più righe, il più veloce, senza rilettura e senza hook |
| `BulkCopyAsync(entities)` (`Zenze.Orm.PostgreSql`) | `COPY` binario di PostgreSQL, più veloce di `BulkInsertAsync` per migliaia di righe; non salta le righe rifiutate, senza rilettura e senza hook |
| `UpdateAsync(entity)`, `UpdateManyAsync` | `UPDATE` delle colonne modificate per chiave primaria; non esegue nulla se non è cambiato nulla |
| `InsertIgnoreAsync`, `InsertManyIgnoreAsync`, `BulkInsertIgnoreAsync` | lo stesso, saltando le righe che il database rifiuta, come lo fa il database (vedi sotto); una riga saltata non viene riletta, tiene le sue modifiche (tranne con `BulkInsertIgnoreAsync`) e non esegue hook |
| `UpdateIgnoreAsync`, `UpdateManyIgnoreAsync`, `DeleteIgnoreAsync`, `DeleteManyIgnoreAsync`, `DeleteWhereIgnoreAsync`, `DeleteAllIgnoreAsync` (`Zenze.Orm.MySql`; `Zenze.Orm.Sqlite` ha quelli di update) | lo stesso, saltando le righe che il database rifiuta con `UPDATE IGNORE` e `DELETE IGNORE` (MySQL, MariaDB) o `UPDATE OR IGNORE` (SQLite); dove il database non ha quell'istruzione (PostgreSQL, e `DELETE` su SQLite) lo rifiuta con `NotSupportedException` quando la query viene costruita |
| `RefreshAsync(entity)` | rilegge la riga |
| `DeleteAsync(entity)`, `DeleteManyAsync(entities)`, `DeleteWhereAsync(where)` | `DELETE` per chiave (una istruzione per entity, in una transazione per più entity), o per condizioni (mai con condizioni vuote) |
| `DeleteAllAsync()` | `DELETE` di tutte le righe, senza condizioni: il modo esplicito di svuotare la tabella (è una `DELETE`, non una `TRUNCATE`: fa scattare i trigger e non azzera gli auto-increment) |

Le varianti `Ignore` usano la forma nativa di ogni database, con il suo significato:

| Database | Insert | Update | Delete |
|---|---|---|---|
| MySQL | `INSERT IGNORE`: salta le righe in conflitto su una chiave unica o che violano una foreign key o un CHECK, e trasforma altri errori (ad esempio un valore troppo lungo) in avvisi, adattando il valore | `UPDATE IGNORE`, lo stesso; la riga viene riletta | `DELETE IGNORE`: salta le righe che violano una foreign key, che non vengono contate |
| MariaDB | `INSERT IGNORE`, come MySQL | rifiutato: MariaDB non dice quali righe salta `UPDATE IGNORE` | `DELETE IGNORE`, come MySQL |
| PostgreSQL | `ON CONFLICT DO NOTHING`: salta solo i conflitti di chiave unica e dei vincoli di esclusione | nessuno: PostgreSQL non ha un `UPDATE` del genere | nessuno: PostgreSQL non ha una `DELETE` del genere |
| SQLite | `INSERT OR IGNORE`: salta le violazioni di UNIQUE, PRIMARY KEY, NOT NULL e CHECK, non quelle delle foreign key | `UPDATE OR IGNORE`, lo stesso | nessuno: SQLite non ha una `DELETE` del genere |

Update e delete saltano le righe rifiutate solo dove il database ha un modo per farlo, quindi le loro forme Ignore arrivano con i pacchetti dei provider: `await users.UpdateIgnoreAsync(user)` con `Zenze.Orm.MySql` o `Zenze.Orm.Sqlite`, oppure `Ignore()` su una `UpdateQuery` o una `DeleteQuery` con `Zenze.Providers.MySql` o `Zenze.Providers.Sqlite` (sulle query del core, `AddModifier(IgnoreModifier.Instance)` è lo stesso, e `Insert` ha già `Ignore()`). Il dialetto scrive il modificatore e lo rifiuta dove il database non ce l'ha, come mostra la tabella. MariaDB non dice quali righe salta `UPDATE IGNORE`, quindi il crudder lo rifiuta con `NotSupportedException` (una `UpdateQuery` con `Ignore()` gira comunque). L'insert è disponibile ovunque, quindi le sue forme Ignore sono sul crudder stesso. Ogni scrittura ha il tag del metodo chiamato, per esempio `/* UserCrudder.UpdateIgnoreAsync */`.

Per saltare solo i conflitti di chiave unica su ogni database, scrivi l'insert con `OnConflictIgnore()`. `BulkInsertIgnoreAsync` non rilegge le righe, quindi non sa quali ha saltato: azzera le modifiche di ogni entity, come `BulkInsertAsync`.

Ogni query è marcata con il crudder e il metodo che l'ha eseguita, così un DBA la trova nei log:

```sql
/* UserCrudder.SelectWhereAsync */ SELECT `users`.`id`, `users`.`email` FROM `users` WHERE `users`.`country` = @p0 ORDER BY `users`.`id` ASC
```

**Join.** Un crudder può unire altre tabelle e filtrare le sue entity su di esse; vengono lette solo le colonne della sua tabella:

```csharp
public sealed class UserQueries(CrudderFactory crudders)
{
    // gli utenti con almeno una sessione attiva: il crudder unisce le sessioni e legge solo le colonne di users
    public async Task<List<User>> GetOnlineAsync()
    {
        UserCrudder users = crudders.Create<UserCrudder>("u");
        SessionTableMap s = crudders.TableMapFactory.Create<SessionTableMap>("s");
        users.JoinTableMap(s, users.Table.Id, s.UserId);   // INNER JOIN; anche JoinType.Left, più coppie di colonne o una condizione ON
        return await users.SelectDistinctWhereAsync(s.Active.EqualTo(true));
    }
}
```

Una join verso le tabelle figlie restituisce una entity per ogni riga collegata: usa i metodi `Distinct` per leggere ogni entity una volta sola.

**Hook.** I crudder eseguono gli hook registrati dopo ogni scrittura di una entity: vedi [Hook](#hook).

---

## Sessioni e transazioni

### La sessione

Una `QuerySession` (una `DbSession` con un dialetto) è un'unità di lavoro: una connessione, aperta dalla data source al primo comando e tenuta finché la sessione non viene chiusa, e al massimo una transazione. In un'applicazione vive per uno scope (ad esempio una richiesta HTTP) e viene chiusa con lui: una transazione rimasta aperta viene annullata e la connessione torna nel pool. Non tenerla in un singleton e non condividerla tra thread.

```csharp
// fuori dalla dependency injection: una sessione su una data source, chiusa quando il lavoro è finito
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using QuerySession session = new(dataSource, MySqlDialect.Instance);
```

Una sessione può anche lavorare su una connessione e una transazione del chiamante (`new DbSession(connection, transaction)`), ad esempio dentro codice che le ha già: in quel caso non apre, non conferma e non annulla mai transazioni.

### Come un crudder sa quale connessione usare

Un crudder non sceglie una connessione: usa la sessione della factory che l'ha creato, e tutti i crudder di una factory condividono la sua sessione, quindi una connessione e una transazione.

```
data source (una per stringa di connessione, per tutta l'applicazione)   il pool di connessioni verso un server
  └─ QuerySession (una per stringa di connessione, in ogni scope)        una connessione, presa alla prima query, e la transazione
       └─ CrudderFactory (una per registrazione, in ogni scope)          la sessione più uno schema di default
            └─ OrderCrudder                                              usa la sessione della factory per ogni query
```

Una `CrudderFactory` riceve il `TableMapFactory` che dà lo schema di default (`new CrudderFactory(session, new TableMapFactory(session, "tenant"))`): i crudder e le mappe che crea senza schema lo prendono (`crudders.Create<OrderCrudder>("o")`); `Create<T>(alias, schema)` e `TableMapFactory.Create<T>(alias, schema)` ne scelgono un altro, anche `null` per il database della connessione.

### Transazioni

`RunInTransactionAsync` esegue un'azione in una transazione: ne apre una, la conferma quando l'azione finisce e la annulla se l'azione lancia un'eccezione. Se la sessione è già in una transazione l'azione si unisce a quella, e conferma e annullamento restano a chi l'ha aperta: così i metodi che scrivono possono chiamarsi tra loro senza sapere chi ha iniziato la transazione.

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

Un gestore opzionale riceve l'eccezione dell'azione dopo l'annullamento e sceglie se rilanciarla; un errore del commit, o di un'azione eseguita dopo di esso, non passa dal gestore, perché non c'è stato nessun annullamento. `BeginTransactionAsync`, `CommitTransactionAsync` e `RollbackTransactionAsync` servono quando la transazione va guidata a mano.

Un crudder apre da sé una transazione solo quando gli serve: l'insert che rilegge la riga con `LAST_INSERT_ID()` su MySQL, le scritture con gli hook, `InsertManyAsync`, `UpdateManyAsync` e `BulkInsertAsync`. Dentro la tua transazione si unisce a quella.

### Dopo il commit

`AfterCommitAsync` esegue un'azione quando i dati scritti fin lì sono confermati: il lavoro che non deve vedere dati che potrebbero ancora essere annullati, come un messaggio a un altro sistema, una cache da svuotare o un log scritto altrove.

```csharp
// IOrderMailer: un servizio della tua applicazione che invia le email
public sealed class CheckoutService(QuerySession session, CrudderFactory crudders, IOrderMailer mailer)
{
    public async Task ConfirmAsync(Order order)
    {
        await session.RunInTransactionAsync(async ct =>
        {
            await crudders.Create<OrderCrudder>().InsertAsync(order, ct);
            // l'email viene inviata solo se l'ordine viene confermato
            await session.AfterCommitAsync(_ => mailer.SendConfirmationAsync(order.Id), ct);
        });
    }
}
```

In una transazione l'azione aspetta il suo commit, anche di una transazione esterna a cui si unisce `RunInTransactionAsync`, e un rollback la scarta; senza transazione viene eseguita subito. Le azioni vengono eseguite in ordine, tutte anche se una fallisce, e l'errore di un'azione fallita viene lanciato dal commit, i cui dati restano confermati.

### Batch

`InsertManyAsync` invia i suoi insert in batch di comandi (`DbBatch`), un round trip ogni 500 entity, quando il driver li supporta (`session.CanBatch`); `session.GetBatchReaderAsync(queries)` invia i tuoi comandi allo stesso modo e ne legge i risultati in ordine.

Per leggere le righe di più crudder in un solo round trip, crea le select con `crudder.CreateSelectQuery(where, distinct, limit, offset, orderBy)` (la select che esegue `SelectWhereAsync`), aggiungile a `crudders.CreateBatch()` con `batch.Add(crudder, select)` e chiama `await batch.ExecuteAsync()`: ogni `Add` restituisce un `BatchRows<TEntity>` le cui `Rows` sono le entity di quella select. Dove il driver non supporta i batch le select girano una dopo l'altra. Un batch si usa una volta sola.

Un batch non richiede cicli, solo le select:

```csharp
public sealed class DashboardQueries(CrudderFactory crudders)
{
    // leggo utenti e sessioni in un solo round trip: ogni select è creata dal suo crudder e aggiunta al batch
    public async Task<(IReadOnlyList<User> Users, IReadOnlyList<Session> Sessions)> GetAsync()
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        SessionCrudder sessions = crudders.Create<SessionCrudder>();
        CrudderBatch batch = crudders.CreateBatch();
        BatchRows<User> userRows = batch.Add(users, users.CreateSelectQuery(limit: 50));
        BatchRows<Session> sessionRows = batch.Add(sessions, sessions.CreateSelectQuery(limit: 50));
        await batch.ExecuteAsync();
        return (userRows.Rows, sessionRows.Rows);
    }
}
```

### Comandi preparati

Di default una sessione esegue i suoi comandi come testo. `session.PrepareCommands = true` prepara ogni comando sul server prima di eseguirlo. Una query del query builder sceglie per sé con `SetPrepared(true)` o `SetPrepared(false)`, e la ridà alla sessione con `SetPrepared(null)` (si legge con `GetPrepared()`, null quando lascia la scelta alla sessione), e una chiamata con testo SQL con le sue `CommandOptions` (`session.ExecuteAsync(sql, new CommandOptions(parameters, Prepare: true))`): la scelta vale solo per quell'esecuzione e cambia come la query viene eseguita, non il suo testo SQL. Le opzioni portano anche i parametri, e un `Dictionary<string, object?>` diventa opzioni da solo, quindi `session.ExecuteAsync(sql, parameters)` resta com'è. Un batch per il driver è un comando solo: sceglie con le sue `BatchOptions` (`session.GetBatchReaderAsync(queries, new BatchOptions(Prepare: true))`), e le scelte delle sue query non contano. Un crudder sceglie per tutte le query che costruisce con `crudder.SetPrepared(true)` (`GetPrepared()`, `SetPrepared(null)` per ridare la scelta alla sessione), compresi i suoi batch interni (l'insert o l'update con la rilettura della riga); una query passata a `SelectQueryAsync` tiene la sua scelta quando ne ha una, mentre un `CrudderBatch` e lo scrittore di `BulkWriteAsync` seguono la sessione.

Preparare costa un round trip in più, e conviene solo per una query eseguita molte volte sulla stessa connessione. MySqlConnector chiude gli statement preparati quando reimposta una connessione presa dal pool (`ConnectionReset=true`, il suo default), quindi con MySQL e MariaDB durano quanto la sessione; Npgsql li conserva nel pool.

```csharp
public sealed class ImportQueries(QuerySession session)
{
    // esegue la stessa ricerca per ogni codice di un import, preparata una volta sulla connessione della sessione
    public async Task<List<long>> GetIdsAsync(IReadOnlyList<string> codes)
    {
        List<long> ids = [];
        foreach (string code in codes)
        {
            SelectQuery idQuery = new SelectQuery()
                .Select("id")
                .From("products")
                .Where(new PredicateCollection().AddComparison("code", code))
                .SetPrepared(true);
            ids.Add(await session.GetScalarAsync<long>(idQuery));
        }
        return ids;
    }
}
```

---

## Più database, schemi e tenant

### Lo schema di una tabella

Una table map può avere uno schema: il database su MySQL e MariaDB, lo schema su PostgreSQL, il database collegato su SQLite. Segue l'alias nelle mappe, nelle factory e nei crudder (`new OrderTableMap("o", "shop")`, `crudders.Create<OrderCrudder>("o", "shop")`); senza schema la tabella viene scritta senza prefisso e si usa il database della connessione.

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

### Un crudder su una mappa creata prima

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

### Più database: le chiavi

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

### Tenant: un database per cliente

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

### Scaffolding di più schemi

Esegui lo scaffold una volta per ogni struttura, ognuna nella sua directory e nel suo namespace (ad esempio `Data/Common` con `Shop.Data.Common`, `Data/TenantFoo` con `Shop.Data.TenantFoo`). I database con la stessa struttura, come i tenant, richiedono un solo scaffold, da uno qualsiasi di loro: lo schema si sceglie a runtime.

---

## Hook

Un hook è codice che gira dopo ogni scrittura che un crudder fa sulla riga di una entity, nella stessa transazione: se lancia un'eccezione, la scrittura viene annullata (su una sessione con una connessione esterna, solo dentro la transazione del chiamante). È il posto giusto per un log delle attività, una outbox o un controllo che ha bisogno del database.

```csharp
// Program.cs: gli hook registrati vengono dati a ogni CrudderFactory
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<ICrudderHook, ActivityLogHook>();

// un hook che scrive una riga del log delle attività per ogni scrittura di una entity, nella stessa transazione
public sealed class ActivityLogHook : ICrudderHook
{
    public async Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken)
    {
        string columns = string.Join(", ", change.Changes.Select(column => $"{column.Column.Name}: {column.OldValue} -> {column.NewValue}"));

        InsertQuery logQuery = Query
            .InsertInto("activity_log")
            .Values(("table_name", change.Table.Name), ("action", change.Action.ToString()), ("row_key", string.Join(",", change.PrimaryKey)), ("changes", columns));
        await session.ExecuteAsync(logQuery, cancellationToken);
    }
}
```

- **Cosa riceve.** `change.Action` (insert, update, delete), `change.Table`, `change.Entity` (con i valori riletti, ad esempio la chiave generata), `change.PrimaryKey` e `change.Changes`: le colonne scritte con il valore vecchio e quello nuovo. Un insert dà le colonne impostate, un update le colonne modificate, un delete nessuna. I valori vecchi vengono dal tracciamento delle modifiche della entity, quindi sono noti solo per una entity letta dal database o già scritta.
- **Quando gira.** Dopo `InsertAsync`, `InsertManyAsync` (una volta per ogni entity), `UpdateAsync`, `UpdateManyAsync`, le loro varianti `Ignore`, `DeleteAsync` e `DeleteManyAsync` (una volta per ogni entity) e le loro varianti `Ignore`, solo quando è stata scritta una riga. La sessione passata all'hook è quella del crudder, quindi quello che l'hook scrive sta nella stessa transazione.
- **Lavoro fuori dal database.** Un hook gira prima del commit: quello che deve succedere solo quando la scrittura è confermata (un messaggio, una cache) va in `session.AfterCommitAsync(...)` dall'hook.
- **Quando non gira.** Le scritture senza entity: `BulkInsertAsync`, `BulkInsertIgnoreAsync`, `BulkCopyAsync`, `DeleteWhereAsync`, `DeleteAllAsync()`, le query scritte a mano; le righe saltate da una variante o da un modificatore `Ignore`.
- **Registrazione.** Ogni `ICrudderHook` registrato nella dependency injection viene dato alla `CrudderFactory` di ogni registrazione, nell'ordine di registrazione; fuori dalla dependency injection passali a `new CrudderFactory(session, hooks: hooks)`. Un crudder riceve gli hook della sua factory quando viene creato, e non si possono cambiare dopo (`crudder.Hooks` è di sola lettura).

---

## Migrazioni

Zenze.Migrations applica in ordine gli script SQL che scrivi tu ai database registrati con Zenze; dopo una modifica dello schema, `zenze scaffold` aggiorna il codice. Gli script non vengono generati dal codice: lo schema resta tuo, scritto in SQL. Aggiungi il pacchetto del tuo database:

```bash
dotnet add package Zenze.Migrations.MySql        # MySQL
dotnet add package Zenze.Migrations.MariaDb      # MariaDB, sopra quello di MySQL
dotnet add package Zenze.Migrations.PostgreSql   # PostgreSQL
dotnet add package Zenze.Migrations.Sqlite       # SQLite
```

**Gli script.** Un file per ogni modifica, in una cartella: `1_users.sql`, `2_orders.sql`, `10_order_notes.sql`. Un file si chiama `N.sql` o `N_nome.sql`, con un nome di lettere, cifre, `.`, `-` e `_`; gli altri file vengono ignorati (anche `3_add users.sql`), due file con lo stesso numero vengono rifiutati. Il numero decide l'ordine (10 viene dopo 2): uno script nuovo con un numero più basso di uno già applicato viene eseguito comunque, dopo, quindi numera ogni script nuovo dopo l'ultimo. Uno script è SQL semplice, anche con più istruzioni, in UTF-8. Uno script già applicato non si cambia mai: se ne scrive uno nuovo. Lo SHA-256 è del file così com'è, fine riga compresi: tienili fissi (ad esempio con `.gitattributes`), altrimenti un checkout con altri fine riga vede ogni script come modificato.

**Cosa succede su ogni database.**
- La tabella della storia (`_zenze_migration` per default) tiene il numero, lo SHA-256 e l'ora di ogni script applicato; viene creata se manca.
- Prima di eseguire qualsiasi cosa, ogni script applicato deve essere ancora nella cartella e uguale: altrimenti le migrazioni si fermano con una `MigrationException`.
- Ogni script nuovo gira in una transazione con la sua riga della storia. Su PostgreSQL e SQLite uno script che fallisce viene annullato; MySQL e MariaDB fanno da soli il commit delle istruzioni DDL, quindi tieni una modifica dello schema per script.
- Un lock impedisce a due istanze di migrare insieme: un lock con nome di tutto il server su MySQL e MariaDB, un advisory lock di tutto il database su PostgreSQL (anche tra i suoi schemi). Le istanze che migrano database diversi dello stesso server si aspettano a vicenda: un `LockName` diverso le tiene separate. Su SQLite ogni script prende il database a turno, e uno script applicato nel frattempo viene saltato.

**All'avvio**, prima che l'applicazione serva le richieste: un errore ferma l'avvio, così l'applicazione non gira mai su un database non migrato.

```csharp
// Program.cs
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMySql("Shop")
    .AddZenzeOrm();
WebApplication app = builder.Build();

// gli script della cartella Migrations, applicati al database registrato senza chiave
MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UseMySql();
await app.ApplyZenzeMigrationsAsync(migrations);

app.Run();
```

Su MariaDB aggiungi `Zenze.Migrations.MariaDb` e sceglilo con `UseMariaDb()`, come registri il database con `AddZenzeMariaDb`.

**Più database e tenant.** Passa le chiavi dei database da migrare: `null` è il database registrato senza chiave. Una registrazione con `KeyedService.AnyKey` risolve una chiave quando gliela chiedi, ma non sa elencare le chiavi: è l'applicazione a elencare i suoi tenant.

```csharp
// Program.cs: il database senza chiave, "common" e i tenant elencati dall'applicazione (ad esempio letti da "common")
// TenantDirectory: il servizio che risolve una chiave nel suo server e schema (vedi I tenant scelti a runtime per chiave)
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMySql("Shop");
builder.AddKeyedZenzeMySql(KeyedService.AnyKey, (provider, key) => provider.GetRequiredService<TenantDirectory>().GetTarget($"{key}"));
WebApplication app = builder.Build();

string[] tenants = ["tenant_foo_0042", "tenant_bar_0001"];
MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UseMySql();
IReadOnlyDictionary<string, int> applied = await app.ApplyZenzeMigrationsAsync(migrations, [null, "common", .. tenants]);   // script applicati, per database
```

Ogni database ha il suo scope, con la sessione e lo schema della sua registrazione; i database prima di un errore restano migrati.

| Opzione | Significato |
|---|---|
| `Directory` | La cartella degli script. |
| `TableName` | La tabella della storia, `_zenze_migration` per default: impostala per tenere una storia esistente. |
| `LockName` | Il nome del lock, `zenze_migration` per default. |
| `LockTimeout` | Quanto aspettare il lock tenuto da un'altra istanza, 30 secondi per default. |
| `BeforeApply` | Una funzione eseguita su ogni database prima dei suoi script, fuori dal lock. |

**Da riga di comando**, con lo stesso provider e la stessa connessione di `zenze scaffold`:

```bash
zenze migrate --provider mysql --directory Migrations   # la connessione da ZENZE_CONNECTION
```

`--schema` esegue gli script in un altro schema (il database su MySQL e MariaDB), `--table`, `--lock-name` e `--lock-timeout` impostano la tabella della storia e il lock. `--schema` viene rifiutato su SQLite. Il codice di uscita è 0 in caso di successo, 1 per errori della connessione, del database, degli script o del lock, 2 per opzioni del comando sbagliate.

---

## Database e dialetti

Ogni database ha il suo pacchetto, con il suo driver, il suo dialetto e la sua registrazione:

| Pacchetto | Driver | Registrazione | Dialetto |
|---|---|---|---|
| `Zenze.Providers.MySql` | MySqlConnector | `AddZenzeMySql`, `AddKeyedZenzeMySql` | `MySqlDialect` |
| `Zenze.Providers.MariaDb` | MySqlConnector | `AddZenzeMariaDb`, `AddKeyedZenzeMariaDb` | `MariaDbDialect` |
| `Zenze.Providers.PostgreSql` | Npgsql | `AddZenzePostgreSql`, `AddKeyedZenzePostgreSql` | `PostgreSqlDialect` |
| `Zenze.Providers.Sqlite` | Microsoft.Data.Sqlite | `AddZenzeSqlite`, `AddKeyedZenzeSqlite` | `SqliteDialect` |

Il dialetto scrive la stessa query nella sintassi del suo database: virgolette, paginazione, funzioni, upsert, lock. Cosa cambia tra loro:

| | MySQL | MariaDB | PostgreSQL | SQLite |
|---|---|---|---|---|
| Identificatori | `` `name` `` | `` `name` `` | `"name"` | `"name"` |
| Paginazione | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` (`LIMIT -1` per un offset da solo) |
| RETURNING | no (i crudder usano `LAST_INSERT_ID()`) | sugli INSERT | sugli INSERT | sugli INSERT |
| Upsert | `AS new ON DUPLICATE KEY UPDATE` | `ON DUPLICATE KEY UPDATE ... VALUES()` | `ON CONFLICT ... EXCLUDED` | `ON CONFLICT ... EXCLUDED` |
| FULL JOIN | no | no | sì | sì |
| Lock delle righe (`FOR UPDATE`, `FOR SHARE`) | sì | sì | sì | no: una transazione che scrive blocca tutto il database |
| ROLLUP, CUBE, GROUPING SETS, GROUPING() | ROLLUP e GROUPING() | solo ROLLUP | sì | no |
| Index e optimizer hint | sì | sì (MariaDB prima della 12 ignora gli optimizer hint come commenti) | no | no |

**Schema e database.** Su MySQL e MariaDB uno schema è un database, e le tabelle di più database dello stesso server si possono usare in una query. Su PostgreSQL un database contiene gli schemi: le tabelle di più schemi si possono usare in una query, più database richiedono più connessioni. Su SQLite un database è un file: quelli collegati si possono usare in una query sulla connessione che li ha collegati.

**SQLite.** SQLite salva ogni valore con il tipo del valore, non della colonna, e conserva il tipo dichiarato sulla colonna così come è stato scritto. Lo scaffold legge i tipi dichiarati come farebbe MySQL (`INT` è `int`, `INTEGER` e `BIGINT` sono `long`, `BOOLEAN` e `TINYINT(1)` sono `bool`, `DECIMAL` è `decimal`, `DATE`, `DATETIME` e `TIME` sono date e orari) e gli altri nomi con le regole di affinità di SQLite; una sola colonna `INTEGER PRIMARY KEY` è il rowid, riletto dopo l'insert. Microsoft.Data.Sqlite scrive date, orari e GUID (in maiuscolo) come testo, quindi una colonna `UUID` o `CHAR(36)` può essere un `Guid`, una colonna `BLOB(16)` è sempre `byte[]`; il dialetto SQLite passa i decimali delle query che scrive come `double` (i parametri dell'SQL scritto a mano arrivano al driver così come sono), perché il driver li scriverebbe come testo, che SQLite non confronta come numeri con le espressioni e gli aggregati. Una colonna `DECIMAL` salva i numeri con la precisione di un `double`, non i decimali esatti di MySQL e PostgreSQL. SQLite è adatto alle applicazioni che tengono i dati in un file e allo sviluppo locale senza un server. Il codice generato da uno schema MySQL o PostgreSQL funziona anche su un file SQLite con le stesse tabelle, ma i tipi, `LIKE` (che non distingue maiuscole e minuscole per le lettere ASCII), le collation e i lock si comportano in modo diverso: i test su SQLite non sostituiscono i test sul database vero.

**Cosa viene rifiutato.** La maggior parte dei costrutti che un database non può eseguire viene rifiutata quando la query viene costruita, con un messaggio che dice cosa usare al suo posto (ad esempio `GROUPING SETS` su MariaDB). Le funzioni di un pacchetto di database (ad esempio `JsonExtract`, `GroupConcat`) vengono scritte così come sono: usale solo sul loro database.

---

## Zenze, EF Core e Dapper

Un confronto onesto: cosa fa meglio ciascuno e cosa Zenze non fa. I numeri delle prestazioni sono in [Prestazioni](#prestazioni), misurati da un benchmark che fa parte di questo repository.

| | EF Core | Dapper | Zenze |
|---|---|---|---|
| Approccio | ORM: code first o database first, LINQ | SQL scritto a mano, righe trasformate in oggetti | database first: query builder dalla forma dell'SQL e CRUD generato dallo schema |
| Come scrivi una query | LINQ, tradotto in SQL da EF | testo SQL | metodi fluenti con i nomi delle clausole SQL, oppure testo SQL |
| L'SQL che viene eseguito | scritto da EF: a volte complesso (split query, subquery correlate) | esattamente il tuo | il tuo, tramite il builder; le query dei crudder sono marcate con il metodo che le ha eseguite |
| Nomi di tabelle e colonne controllati dal compilatore | sì, dal modello | no, sono stringhe | sì, dalle mappe generate (le stringhe restano possibili) |
| Righe in oggetti | automatico: entity e proiezioni | automatico per nome di colonna, con codice generato a runtime | entity generate; DTO e record per nome di colonna, oppure letti con una funzione che scrivi tu |
| Tracciamento delle modifiche | tutto il grafo, nel contesto | nessuno | ogni entity tiene traccia delle colonne modificate; niente grafo, niente contesto |
| Relazioni | navigation, `Include`, lazy loading | multi-mapping a mano | metodi generati per leggere le righe correlate tramite foreign key; join esplicite |
| Insert con rilettura di chiave e default | sì | a mano | sì, anche delle colonne generate e con `ON UPDATE` |
| Molte righe | `AddRange` e `SaveChanges`, a batch | `Execute` con una lista: un comando per riga, senza batch | `InsertManyAsync` (a batch, chiavi rilette) e `BulkInsertAsync` (`INSERT` su più righe) |
| Funzionalità dei database | tramite il provider, in parte | qualsiasi, come SQL a mano | nel dialetto: upsert, `RETURNING`, window function, `GROUPING SETS`, lock, optimizer hint, named lock di MySQL |
| Schemi e tenant | schema nel modello, connessione per contesto | a mano | schema di ogni tabella scelto a runtime, registrazioni con chiave e per scope, un pool per server |
| Hook | molti interceptor | nessuno | `ICrudderHook` dopo ogni scrittura di una entity, `AfterCommitAsync` |
| Migrazioni | sì, generate dal modello | no | script SQL scritti da te, applicati con `Zenze.Migrations` (facoltativo): la fonte di verità è lo schema, non un modello |
| Database | molti provider (SQL Server, PostgreSQL, MySQL, SQLite, Oracle, Cosmos DB...) | qualsiasi driver ADO.NET | MySQL, MariaDB, PostgreSQL, SQLite; `Zenze.Ado` funziona con qualsiasi driver ADO.NET |
| Test | provider in memoria e SQLite | database vero | database vero (un file SQLite solo per un'applicazione su SQLite) |
| Velocità | riferimento | vicina ad ADO.NET puro | legge come Dapper; scrive dal 4 al 20% più lentamente di Dapper sui server (rilegge la riga); fino al 50% di tempo in meno di EF Core tuned nelle scritture su MySQL, MariaDB e SQLite; vedi [Prestazioni](#prestazioni) |
| Maturità ed ecosistema | molto maturo, grande ecosistema, strumenti e documentazione | molto maturo, molto diffuso | giovane (0.x): l'API può ancora cambiare, comunità piccola, documentato da questo README |

**Quando Zenze non è la scelta giusta.** Vuoi LINQ, le navigation property o il lazy loading (Zenze è un micro ORM: le join si scrivono esplicitamente); ti servono SQL Server o Oracle; ti appoggi ai test in memoria; ti serve la concorrenza ottimistica integrata; vuoi trasformare le colonne JSON in oggetti automaticamente; ti serve una libreria con anni di produzione alle spalle.

**Quando Zenze è adatto.** Vuoi scrivere e leggere l'SQL che viene eseguito, con i nomi controllati dal compilatore; il tuo team o il tuo DBA rivede le query; lavori su MySQL, MariaDB, PostgreSQL o SQLite e vuoi usarne le funzionalità; vuoi un CRUD tipizzato senza contesto, con le modifiche scritte colonna per colonna; ti servono schemi o tenant scelti a runtime.

---

## Prestazioni

Sui server di database Zenze legge veloce quanto ADO.NET puro e Dapper, scrive un po' più lentamente perché rilegge la riga scritta, ed è veloce quanto EF Core o di più. I numeri vengono dal benchmark in [benchmarks/Zenze.Benchmarks](https://github.com/catinaboxsoftware/zenze/tree/main/benchmarks/Zenze.Benchmarks), che puoi eseguire tu stesso.

### Cosa si misura

Ogni operazione apre la propria sessione o connessione, come una richiesta web, su una tabella di 10.000 righe (`id`, `name`, `notes`, `created_at`, `status`, `updated_at` e una colonna generata dal database):

- **Una riga per chiave**, **100 righe** (`id <= 100`, ordinate) e **10.000 righe** (tutta la tabella, ordinata).
- **Insert**, con rilettura della chiave: Zenze rilegge anche l'intera riga, con i default e la colonna generata, come fanno i suoi crudder; Dapper e ADO.NET rileggono solo la chiave.
- **Update**: legge una riga, cambia `notes` e la salva.

Cinque modi di fare lo stesso lavoro: **Zenze** (il crudder generato), **Dapper**, **ADO.NET** puro, **EF Core** (un nuovo contesto per ogni operazione, `AsNoTracking` nelle letture) ed **EF Core tuned** (`DbContext` da pool e query compilate, come lo si ottimizza in produzione).

### Ambiente

| | |
|---|---|
| Data | 29 novembre 2026 |
| Macchina | Apple M5, 10 core, 32 GB di RAM, macOS 27.2.1 |
| Runtime | .NET 10.0.403, build Release, BenchmarkDotNet 0.15.2 |
| Esecuzione | job `short`, 3 lanci da 6 iterazioni di riscaldamento e 15 misurate per ogni benchmark |
| Zenze | 0.3.1 |
| Altri | Dapper 2.1.100; EF Core 10.0.15 (Npgsql 10.0.1, Microsoft.EntityFrameworkCore.Sqlite 10.0.15, Microting.EntityFrameworkCore.MySql 10.0.7); Npgsql 10.0.3; MySqlConnector 3.0.0; Microsoft.Data.Sqlite 10.0.15 |
| Database | PostgreSQL 18.7, MySQL 9.7.4 e MariaDB 12.3.4, installati con Homebrew sulla stessa macchina e raggiunti su `127.0.0.1`, con la durabilità del commit ridotta (`synchronous_commit=off`; `innodb_flush_log_at_trx_commit=2` e `sync_binlog=0`) perché il disco non nasconda il costo delle librerie; SQLite 3 su file, in modalità WAL con `synchronous=NORMAL` |

### Risultati

Ogni cella è il tempo medio di una operazione e la memoria che alloca. **Grassetto**: entro il 5% della più veloce della riga. `~`: una misura instabile (deviazione standard sopra il 10% della media), da non commentare. Confronta le librerie **dentro lo stesso database**, non i database tra loro: SQLite gira dentro il processo, senza rete, gli altri passano dal loopback.

**SQLite 3 (WAL, synchronous=NORMAL)**

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | 5,4 µs · 7,8 KB | 4,2 µs · 2,8 KB | **3,2 µs** · 1,8 KB | 10,1 µs · 8,6 KB | 28,2 µs · 65,1 KB |
| 100 righe | **66,3 µs** · 41,5 KB | 78,6 µs · 46,6 KB | ~73,5 µs · 34,0 KB | 82,4 µs · 59,4 KB | 100 µs · 118 KB |
| 10.000 righe | **7,35 ms** · 3,5 MB | 8,47 ms · 4,4 MB | **7,09 ms** · 3,3 MB | 8,25 ms · 5,1 MB | 8,37 ms · 5,2 MB |
| Insert | 18,0 µs · 11,3 KB | 16,4 µs · 2,7 KB | **15,0 µs** · 1,9 KB | 26,4 µs · 18,4 KB | 42,8 µs · 71,1 KB |
| Update | 18,9 µs · 17,7 KB | 12,4 µs · 4,2 KB | **10,8 µs** · 2,7 KB | 29,4 µs · 23,6 KB | 49,0 µs · 79,5 KB |

**MySQL 9.7.4**

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | **84,8 µs** · 14,5 KB | **83,0 µs** · 9,4 KB | **82,1 µs** · 7,5 KB | **83,9 µs** · 10,6 KB | 126 µs · 91,6 KB |
| 100 righe | **137 µs** · 35,6 KB | 140 µs · 40,9 KB | **132 µs** · 27,4 KB | 141 µs · 49,0 KB | 183 µs · 132 KB |
| 10.000 righe | **3,26 ms** · 2,3 MB | 3,92 ms · 3,3 MB | **3,34 ms** · 2,1 MB | 4,26 ms · 3,9 MB | 4,17 ms · 4,0 MB |
| Insert | 113 µs · 20,8 KB | **98,6 µs** · 6,7 KB | 107 µs · 6,5 KB | 184 µs · 25,7 KB | ~232 µs · 103 KB |
| Update | 172 µs · 27,9 KB | **151 µs** · 12,7 KB | **147 µs** · 10,4 KB | ~337 µs · 32,5 KB | 313 µs · 113 KB |

**MariaDB 12.3.4**

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | **79,7 µs** · 14,4 KB | **80,1 µs** · 9,4 KB | **76,8 µs** · 7,4 KB | **79,2 µs** · 10,6 KB | 114 µs · 91,3 KB |
| 100 righe | 128 µs · 35,7 KB | 125 µs · 40,9 KB | **119 µs** · 27,3 KB | 130 µs · 48,9 KB | 169 µs · 131 KB |
| 10.000 righe | **2,93 ms** · 2,3 MB | 3,70 ms · 3,2 MB | **2,86 ms** · 2,1 MB | 3,97 ms · 3,9 MB | 4,01 ms · 4,0 MB |
| Insert | **85,3 µs** · 18,2 KB | **82,0 µs** · 6,6 KB | **81,8 µs** · 6,4 KB | 154 µs · 25,6 KB | 186 µs · 103 KB |
| Update | 131 µs · 27,8 KB | **117 µs** · 12,6 KB | **115 µs** · 10,4 KB | 221 µs · 32,3 KB | 259 µs · 113 KB |

**PostgreSQL 18.7**

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | 54,1 µs · 8,7 KB | **50,9 µs** · 3,5 KB | **51,7 µs** · 2,5 KB | 59,3 µs · 4,6 KB | 79,6 µs · 58,0 KB |
| 100 righe | 84,9 µs · 29,9 KB | ~171 µs · 35,0 KB | **79,6 µs** · 22,6 KB | ~161 µs · 43,0 KB | ~136 µs · 98,4 KB |
| 10.000 righe | **2,82 ms** · 2,2 MB | 3,44 ms · 3,2 MB | **2,72 ms** · 2,1 MB | 3,69 ms · 3,9 MB | 3,55 ms · 4,0 MB |
| Insert | ~67,0 µs · 12,6 KB | 59,3 µs · 3,4 KB | **53,6 µs** · 2,7 KB | 62,8 µs · 15,0 KB | 88,6 µs · 64,9 KB |
| Update | 110 µs · 19,1 KB | **93,3 µs** · 5,1 KB | **91,9 µs** · 4,2 KB | 112 µs · 16,0 KB | 129 µs · 68,6 KB |

### Come leggerli

- **Letture:** Zenze è alla pari con Dapper e ADO.NET sui server e davanti a EF Core in ogni lettura, fino al 19% del suo tempo su una riga di SQLite. Rispetto a EF Core tuned le letture di una riga e di 100 righe sono alla pari, tranne su SQLite dove Zenze impiega dal 20 al 50% in meno, e Zenze impiega dal 10 al 25% in meno su 10.000 righe.
- **Scritture:** Zenze impiega dal 4% al 20% in più di Dapper e ADO.NET sui server, tralasciando le celle instabili (di più su SQLite, dove un'intera operazione dura 10–20 µs), perché rilegge la riga per darti chiavi, default e colonne generate, cosa che loro non fanno. Rispetto a EF Core tuned impiega dal 30 al 50% in meno su MySQL, MariaDB e SQLite, e circa lo stesso su PostgreSQL.
- **Memoria:** Zenze alloca da 1,5 a 4,5 volte quello che alloca Dapper su righe singole e scritture, tra 0,6 e 1,9 volte quello che alloca EF Core tuned, e una frazione (0,1–0,7) di quello che alloca EF Core con un nuovo contesto per ogni operazione.
- **Cosa questi numeri non dicono:** una macchina, un solo carico (operazioni in sequenza, un thread), niente join, niente righe larghe, niente rete tra host, una run breve. Prendili come un'indicazione, i rapporti più che i microsecondi, e misura il tuo carico.

Per eseguirlo servono l'SDK .NET e, per i server, Docker (il benchmark avvia `mysql:9.7`, `postgres:18` e `mariadb:12.3` con Testcontainers) oppure i tuoi server, di cui passi le stringhe di connessione in `ZENZE_BENCH_MYSQL`, `ZENZE_BENCH_MARIADB` e `ZENZE_BENCH_POSTGRESQL`:

```bash
# esegue i benchmark di ogni database (SQLite non richiede altro), con il report in BenchmarkDotNet.Artifacts
dotnet run -c Release --project benchmarks/Zenze.Benchmarks -- --filter '*' --job short --launchCount 3 --warmupCount 6 --iterationCount 15
```

---

## Da EF Core a Zenze

Zenze non traduce il LINQ e non tiene traccia di un grafo di oggetti: le query le scrivi tu, e ogni lettura va al database. Cosa scrivi al posto di:

| EF Core | Zenze |
|---|---|
| `DbContext` | `QuerySession` (connessione e transazione) più una `CrudderFactory` |
| `context.Users.FindAsync(id)` | `crudders.Create<UserCrudder>().SelectByPrimaryKeyAsync(id)`; legge sempre il database, non c'è una entity tracciata da restituire |
| `context.Users.Where(...).ToListAsync()` | `SelectWhereAsync(users.Table.Country.EqualTo("IT"))`, oppure una `SelectQuery` letta con `SelectQueryAsync` |
| `AsNoTracking()` | non serve: nessun contesto traccia niente, solo ogni entity le sue colonne modificate |
| `.Select(u => new UserDto(...))` | una `SelectQuery` con le colonne del DTO, letta con `GetRowsAsync(query, read)` |
| `Skip`, `Take` | `Offset`, `Limit`, oppure `limit` e `offset` delle letture del crudder |
| `EF.Functions.Like(u.Name, pattern)` | `AddLike(u.Name, pattern, escape)` |
| `Add` / `AddRange` + `SaveChangesAsync` | `InsertAsync`, `InsertManyAsync` (chiave riletta), `BulkInsertAsync` (senza rilettura) |
| change tracking + `SaveChangesAsync` | la entity tiene traccia delle colonne modificate; `UpdateAsync` le scrive |
| `Remove` + `SaveChangesAsync` | `DeleteAsync`, `DeleteWhereAsync` |
| `SaveChangesAsync` che scrive più entity in una transazione | ogni scrittura è un comando a sé: mettile in `RunInTransactionAsync` |
| `ExecuteUpdateAsync`, `ExecuteDeleteAsync` | `UpdateQuery`, `DeleteQuery` (oppure `DeleteWhereAsync` del crudder) |
| `Include`, `ThenInclude` | una query che seleziona solo le colonne del tuo DTO, con le sue join, letta con `GetRowsAsync` |
| lazy loading | niente: ogni query è esplicita, quindi niente query N+1 nascoste |
| una navigation in una `Where` (`u.Sessions.Any(...)`) | `JoinTableMap` sul crudder, oppure `AddExists` / `In` con una subquery |
| `SaveChangesInterceptor` | `ICrudderHook`, eseguito dopo la scrittura di ogni entity, nella sua transazione |
| `DbTransactionInterceptor.TransactionCommitted` | `AfterCommitAsync` sulla sessione |
| `Database.BeginTransactionAsync` | `RunInTransactionAsync`, oppure `BeginTransactionAsync` / `CommitTransactionAsync` sulla sessione |
| `FromSql`, `Database.SqlQuery`, `Database.ExecuteSql` | `GetRowsAsync(sql, read, parameters)`, `GetScalarAsync`, `ExecuteAsync(sql, parameters)` |
| concurrency token (`[ConcurrencyCheck]`, row version) | niente di integrato: aggiungi la colonna di versione alla condizione di una `UpdateQuery` e controlla le righe aggiornate |
| `dotnet ef dbcontext scaffold` | `zenze scaffold` |
| provider in memoria per i test | test su un database vero (ad esempio Testcontainers) |

Le migrazioni non vengono generate dal modello: scrivi la modifica come script SQL, applicala con [Zenze.Migrations](#migrazioni) (o con lo strumento che usi), e riesegui `zenze scaffold`.

---

## Da Dapper a Zenze

Dapper aggiunge alla connessione dei metodi che eseguono testo SQL e trasformano le righe in oggetti in base al nome delle colonne. La parte di Zenze più vicina è `Zenze.Ado`: testo SQL con parametri su una sessione. Le righe vengono trasformate nelle tue classi e nei tuoi record in base al nome delle colonne, oppure lette da una funzione che scrivi tu, oppure come le entity generate dallo schema; il query builder scrive l'SQL e i suoi parametri quando non vuoi scriverli a mano.

| Dapper | Zenze |
|---|---|
| `connection.QueryAsync<User>(sql, new { id })` | `session.GetRowsAsync<User>(sql, new Dictionary<string, object?> { ["@id"] = id })` (per nome di colonna), oppure `GetRowsAsync(sql, reader => new User(...), parametri)` con una funzione che scrivi tu, oppure una lettura del crudder (`SelectWhereAsync`, `SelectQueryAsync`) con la entity generata |
| `QueryFirstOrDefaultAsync<T>`, `QuerySingleAsync<T>` | `GetRowAsync<T>` (trasforma solo la prima riga: aggiungi un `LIMIT` per chiederne una sola al database), `GetDataRowViewAsync`, oppure `SelectByPrimaryKeyAsync` del crudder |
| `ExecuteAsync(sql, param)` | `ExecuteAsync(sql, parameters)`, oppure `ExecuteAsync(query)` |
| `ExecuteScalarAsync<T>` | `GetScalarAsync<T>` |
| `ExecuteReaderAsync`, `QueryUnbufferedAsync` | `GetReaderAsync`, leggendo le righe una alla volta |
| `QueryMultipleAsync` | `GetBatchReaderAsync(queries)` (un solo round trip), oppure `GetDataSetAsync` |
| oggetto anonimo o `DynamicParameters` | un `Dictionary<string, object?>` con i nomi dell'SQL, oppure il query builder, che crea i parametri |
| parametro lista (`WHERE id IN @ids`) | `AddComparison(u.Id, ids, Operator.In)`: un parametro per valore, e una lista vuota diventa una condizione sempre falsa |
| multi-mapping (`QueryAsync<A, B, R>(sql, map, splitOn: ...)`) | una SELECT delle colonne che ti servono dalle tabelle unite, letta in un DTO per nome di colonna |
| `connection.BeginTransaction()` e `transaction:` a ogni chiamata | `RunInTransactionAsync`: la sessione passa la transazione a ogni comando |
| `SqlMapper.AddTypeHandler` | la trasformazione converte numeri, enumerazioni, date, GUID e booleani, oppure la funzione di lettura che scrivi tu converte i valori; le entity generate convertono già le colonne ENUM e i tipi di PostgreSQL |
| Dapper.Contrib `GetAsync`, `InsertAsync`, `UpdateAsync`, `DeleteAsync` | il crudder: `SelectByPrimaryKeyAsync`, `InsertAsync` (chiave e default riletti), `UpdateAsync` (solo le colonne modificate), `DeleteAsync` |

**Un passo alla volta.** Zenze può lavorare su una connessione e una transazione che hai già: `new QuerySession(new DbSession(connection, transaction), MariaDbDialect.Instance)`. Se l'altra libreria apre e chiude le sue transazioni mentre la sessione vive, passa un `IExternalTransactionManager` (mostra la transazione corrente e apre, conferma e annulla tramite l'altra libreria): `new DbSession(connection, transactionManager)`. La sessione si unisce alla transazione in corso, letta a ogni comando, e quando non c'è `RunInTransactionAsync` ne apre una tramite il gestore, così anche una scrittura di più comandi è atomica. La sessione le usa così come sono e lascia a te commit e rollback, quindi Dapper e Zenze possono girare nella stessa transazione mentre il codice si sposta una query alla volta.

**Cosa guadagni.** Ogni valore va in un parametro, anche nelle query costruite con condizioni scelte a runtime, che con Dapper spesso si costruiscono concatenando stringhe; i nomi di tabelle e colonne vengono dalle mappe generate, quindi una colonna rinominata rompe la compilazione invece della query; e il codice di lettura generato non ha bisogno di una cache di trasformazioni costruite a runtime.

---

## Approfondimento: il comando scaffold

```
zenze scaffold --provider <name> --output <directory> --namespace <namespace> [options]
```

| Opzione | Significato |
|---|---|
| `--output <directory>` | La directory del codice generato. Una directory per insieme di modelli generati (schema radice e dipendenze referenziate): i file delle tabelle che non esistono più vengono cancellati dalle sue cartelle generate (`Entities/Generated`, `Enums`, `TableMaps`, `Crudders/Generated`; con `--mode query` solo `Enums` e `TableMaps`). |
| `--namespace <namespace>` | Il namespace radice: il codice va nei suoi namespace `Entities`, `TableMaps`, `Crudders` ed `Enums`. |
| `--mode <mode>` | Cosa viene generato: `orm` (default) le entity, le table map, i crudder e le enumerazioni, per `Zenze.Orm`; `query` solo le table map e le enumerazioni, per il query builder di `Zenze.Queries` (vedi [Solo il query builder](#solo-il-query-builder)). |
| `--connection <string>` | La stringa di connessione; per default la variabile d'ambiente `ZENZE_CONNECTION`. Il database letto è quello della connessione (per PostgreSQL, lo schema corrente: il primo del `search_path`; per SQLite, il database `main` del file, ad esempio `Data Source=app.db`). |
| `--provider <name>` | Obbligatoria: `mysql`, `mariadb`, `postgresql` o `sqlite`. |
| `--singularize` | Nomi delle entity al singolare inglese: `users` dà `User`, `order_items` dà `OrderItem`. Per default una entity ha il nome della sua tabella, in PascalCase (`Users`). |
| `--entity-suffix <suffix>` | Il suffisso dei nomi delle entity, `Entity` per default, aggiunto come dice `--entity-suffix-policy`. |
| `--entity-suffix-policy <policy>` | `auto` (default): il suffisso solo sui nomi in conflitto con un tipo .NET usato dal codice generato o con una parte del namespace (`Task` dà `TaskEntity`); `all`: su ogni nome calcolato da una tabella (`users` dà `UsersEntity`). I nomi scelti con `--entity-name` restano come sono. |
| `--entity-name <[schema.]table=Name>` | Il nome della entity di una tabella, scelto a mano; ripetibile (ad esempio `--entity-name utenti=Utente` per tabelle con nomi in un'altra lingua). |
| `--exclude-table <table>` | Una tabella esclusa dal codice generato, ad esempio quella di uno strumento di migrazione; ripetibile. Un nome che non è una tabella del database viene rifiutato. |
| `--guid-policy <policy>` | Quali colonne di MySQL, MariaDB e SQLite sono `Guid`: `manual` (default) le colonne `uuid` e quelle indicate con `--guid`; `auto` ogni colonna `uuid`, `char(36)` e `binary(16)`; `never` nessuna (`uuid` e `char(36)` sono `string`, `binary(16)` è `byte[]`). Su PostgreSQL `uuid` è sempre `Guid`, perché Npgsql non lo legge né lo confronta come testo, quindi `never` viene rifiutato. Su SQLite i tipi dichiarati `UUID`, `GUID` e `UNIQUEIDENTIFIER` valgono come `uuid`, mentre `binary(16)` e `BLOB(16)` restano `byte[]`, perché Microsoft.Data.Sqlite scrive i GUID come testo. Il codice generato scrive come testo i GUID `char(36)` e `uuid` e li legge in entrambe le forme, quindi funzionano con qualsiasi `GuidFormat` di MySqlConnector; `binary(16)` come `Guid` richiede il `GuidFormat` che corrisponde ai byte salvati (ad esempio `GuidFormat=Binary16`), e con un formato del genere ogni colonna `binary(16)` va letta come `Guid`. Una colonna `char(36)` con testo diverso da un GUID richiede `GuidFormat=None`, perché per default MySqlConnector legge ogni `char(36)` come un GUID. |
| `--guid <[schema.]table.column>` | Una colonna `char(36)` o `binary(16)` letta come `Guid`, con `--guid-policy manual`; ripetibile. |
| `--custom-relations <file>` | Aggiunge i percorsi ordinati di un file JSON (vedi [Relazioni custom](#relazioni-custom)). |
| `--schema-alias <fisico=generato>` | Sostituisce un nome esatto di schema nei metadati generati; ripetibile (vedi [Alias degli schemi](#alias-degli-schemi)). |
| `--help` | Mostra l'uso. |

Il codice di uscita è 0 in caso di successo, 1 per errori di database, di schema o sui file, 2 per argomenti sbagliati.

**Cosa viene generato.** Solo le tabelle di base (niente viste); le colonne, con i commenti come documentazione; le chiavi primarie; le chiavi auto-increment e identity, e il rowid di SQLite (rilette dopo l'insert); le colonne generate (in sola lettura, rilette dopo le scritture); le colonne con `ON UPDATE` (rilette dopo gli update); le colonne ENUM e i tipi enumerazione di PostgreSQL (un'enumerazione con le conversioni; su PostgreSQL i valori vengono convertiti con un cast, perché non converte un parametro di testo). Le foreign key generano i metodi per leggere la riga referenziata e le righe referenzianti quando entrambe le tabelle sono incluse nello scaffold.

**Chiavi primarie.** Ogni tabella ha bisogno di una chiave primaria: il crudder legge e scrive le righe per chiave, e lo scaffold rifiuta uno schema con tabelle che ne sono prive, nominandole tutte. Aggiungi la chiave, oppure escludi la tabella con `--exclude-table` (ad esempio un log o la tabella di uno strumento).

**Nomi.** I nomi di tabelle e colonne diventano PascalCase (`created_at` e `createdAt` danno `CreatedAt`, `CREATED_AT` dà `CreatedAt`). Un nome che non compilerebbe riceve un suffisso: una entity con il nome di un tipo .NET usato dal codice generato (`Task`, `Type`, `File`...) o di una parte del namespace riceve il suffisso delle entity (`Entity` per default); una colonna con il nome di un membro delle classi generate riceve `Column`. Due tabelle che danno lo stesso nome di classe vengono rifiutate: scegli un nome con `--entity-name`.

**Rieseguilo** ogni volta che lo schema cambia: i file generati seguono lo schema, i tuoi file partial restano come sono. I modelli interni senza alias esplicito restano indipendenti dal nome del database sorgente; i modelli cross-schema e gli alias espliciti conservano un riferimento allo schema generato risolvibile a runtime (vedi [Più database, schemi e tenant](#più-database-schemi-e-tenant)).

### Relazioni custom

`--custom-relations customRelations.json` legge un file JSON contenente un array di percorsi. Ogni percorso è un array ordinato di oggetti `TableRelation`. Aggiunge percorsi espliciti alle foreign key dirette lette dal database; il generatore non deduce percorsi arbitrari da colonne omonime. Le colonne aggiuntive di una tabella associativa non impediscono un percorso custom molti-a-molti.

Per le tabelle `user(userId)`, `userProfile(userId, profileId, role)` e `profile(profileId)`, salva questo contenuto in `customRelations.json`:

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

Ogni elemento di `columns` contiene esattamente due nomi di colonne esistenti: `[colonnaPartenza, colonnaArrivo]`. Più coppie sono combinate con `AND`; l'ordine viene conservato anche nell'inversa. Il passo successivo deve partire dalla tabella e dallo schema raggiunti dal precedente. Un passo può ripetere una tabella: passa un'occorrenza distinta della mappa e un alias SQL distinto per ciascun uso. Le uguaglianze custom fra colonne sono dichiarazioni SQL esplicite: la compatibilità dei tipi segue il database, non l'uguaglianza dei tipi CLR usati per leggere le colonne.

| Campo | Contratto |
|---|---|
| `sourceTable`, `targetTable` | Nomi fisici delle tabelle, prima delle trasformazioni dei nomi C#. |
| `cardinality` | Obbligatoria: `OneToOne`, `OneToMany`, `ManyToOne` o `ManyToMany`. |
| `columns` | Un array non vuoto di array di stringhe con due elementi. |
| `sourceSchema`, `targetSchema` | Nomi degli schemi generati opzionali, dopo `--schema-alias`. Se omessi, il primo passo è interno allo schema radice e i successivi continuano nello schema precedente. Per un passo cross-schema indica entrambi gli estremi. |

```bash
zenze scaffold --provider mysql --output Data --namespace App.Data \
  --custom-relations customRelations.json \
  --schema-alias 'tenant_123=tenant_#'
```

Il generatore produce il metodo diretto e il percorso inverso sulla tabella finale. Qui sono `GetRelatedProfileListByUserIdAsync` e `GetRelatedUserListByProfileIdAsync`. I metodi delle FK dirette restano disponibili, inclusa la lista delle associazioni `userProfile` con i loro valori di `role`.

Le foreign key automatiche sono `ManyToOne`, con inversa `OneToMany`; i vincoli `UNIQUE` non cambiano il contratto di lista dell'inversa. Un percorso custom restituisce una lista quando almeno un passo è `OneToMany` o `ManyToMany`. Un percorso singolo restituisce null se assente e genera un'eccezione se trova più righe. Una foreign key diretta filtra la tabella correlata con i valori dell'entity, e un valore NULL restituisce null o una lista vuota senza query. I percorsi a più passi partono dalla riga sorgente, identificata dalla chiave primaria, e uniscono le tabelle correlate con `DISTINCT`, restituendo ogni riga di destinazione una volta sola anche se più associazioni vi conducono. Questi metodi leggono i dati: non sincronizzano le scritture delle relazioni né applicano filtri non dichiarati alle colonne delle associazioni.

```csharp
using System.Collections.Generic;
using System.Threading.Tasks;
using App.Data.Crudders;
using App.Data.Entities;
using App.Data.TableMaps;
using Zenze.Orm;

// Legge i profili attraverso l’associazione, creando internamente le mappe del percorso.
public sealed class UserProfiles(CrudderFactory crudders)
{
    public Task<List<Profile>> ReadAsync(User user)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        return users.GetRelatedProfileListByUserIdAsync(user);
    }
}
```

I metodi di relazione accettano l’entity sorgente e un cancellation token opzionale. Creano una mappa per ogni occorrenza del percorso con alias SQL distinti tramite la `TableMapFactory` condivisa. I passaggi interni ereditano lo schema già risolto della mappa precedente; quelli cross-schema risolvono il riferimento generato di destinazione con la mappa precedente come contesto. Tutti i passaggi usano la sessione e la transazione del crudder sorgente. I nomi delle chiavi composite concatenano le colonne nell’ordine dichiarato; i nomi dei metodi FK diretti usano le colonne referenti. Percorsi diversi che producono lo stesso nome di metodo vengono rifiutati. Proprietà JSON sconosciute, cardinalità mancanti, coppie di colonne non valide, passaggi scollegati e modelli mancanti sono errori prima della scrittura dei file generati.

La CLI legge anche i modelli delle tabelle necessari alle FK cross-schema e ai percorsi custom, seguendo ricorsivamente le loro foreign key dichiarate, e genera queste dipendenze nello stesso output e namespace. Non genera ogni tabella di uno schema esterno. Se i nomi delle classi collidono, usa nomi qualificati come `--entity-name shared.user=SharedUser`. Le esclusioni radice di `--exclude-table` vengono rispettate; un percorso custom esplicito non può riferirsi a un modello escluso. Lo scaffold CLI di SQLite legge solo `main`: i modelli di schemi collegati esterni devono essere forniti programmaticamente al generatore. Con `--mode query` vengono generate le mappe, ma non i metodi ORM delle relazioni.

Per i modelli importati usa un override GUID qualificato con lo schema fisico, come `--guid shared.profile.public_id`. `--guid profile.public_id` senza schema si applica soltanto allo schema radice. Gli override qualificati vengono passati al reader del modello corrispondente e rifiutati se il modello indicato non viene generato, salvo le tabelle radice escluse esplicitamente, i cui override sono già stati validati durante la lettura del catalogo. Questi nomi vengono letti prima di applicare gli alias degli schemi; uno schema qualificato deve corrispondere esattamente alle maiuscole e minuscole del nome fisico.

### Alias degli schemi

`--schema-alias 'tenant_123=tenant_#'` è ripetibile e traduce un nome fisico esatto di schema in un riferimento generato. Non seleziona il database da leggere, non rinomina oggetti nel database, non cambia i namespace CLR e non sostituisce wildcard. Ogni nome fisico viene tradotto una volta; ripetendo la stessa chiave prevale l'ultimo valore. Gli schemi delle relazioni custom usano i nomi generati, quindi il file è riutilizzabile fra database tenant rappresentativi. Le corrispondenze inverse ambigue verso più schemi fisici vengono rifiutate durante la scoperta delle dipendenze custom.

Le relazioni interne non richiedono uno schema esplicito. I modelli cross-schema conservano il riferimento allo schema generato in `DefaultSchema`; lo conserva anche uno schema radice mappato esplicitamente. La factory usa il default del modello prima del proprio; un argomento schema esplicito lo sostituisce e null esplicito continua a indicare il default della connessione. La mappatura comprende anche gli schemi proprietari fissi dei tipi enum/dominio PostgreSQL usati nei cast.

```csharp
using Microsoft.Extensions.Hosting;
using Zenze.Orm;
using Zenze.Providers.MySql;

// Risolve il riferimento allo schema generato quando crea le mappe nello scope corrente.
HostApplicationBuilder builder = Host.CreateApplicationBuilder();
builder.Configuration["ConnectionStrings:Default"] = "Server=localhost;User ID=app;Password=example";
builder
    .AddZenzeMySql()
    .AddZenzeOrm((services, context) => context.SchemaReference == "tenant_#" ? "tenant_456" : context.SchemaReference);
```

Il callback riceve l’`IServiceProvider` dello scope corrente e uno `SchemaResolutionContext` contenente `SchemaReference`, `CallerTable` opzionale con lo schema già risolto e `Session` opzionale. `TableMapFactory` risolve gli schemi delle tabelle e dei tipi fissi prima di costruire le mappe; i costruttori ricevono soltanto nomi risolti e non chiamano il resolver. `CrudderFactory` usa la stessa factory dello scope. Senza callback i riferimenti sono letterali, incluso `tenant_#`; `#` non ha un significato di sostituzione incorporato. Le mappe esistenti passate a un crudder restano invariate. Senza ORM, registra `services.AddZenzeTableMaps(...)` oppure crea un’istanza di `TableMapFactory` con il suo resolver. Un alias cambia soltanto il nome dello schema: tutte le tabelle del percorso devono essere accessibili sulla stessa connessione.

### Solo il query builder

Per scrivere le query a codice senza l'ORM, genera solo le table map e le enumerazioni con `--mode query`, aggiungi il pacchetto del tuo database senza `Zenze.Orm`, e registralo senza `AddZenzeOrm()`:

```bash
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --mode query
```

```
Data/Shop/
  Enums/       UserEnums.g.cs
  TableMaps/   UserTableMap.g.cs, OrderTableMap.g.cs...
```

Le mappe e le enumerazioni dipendono solo da `Zenze.Queries`, come i pacchetti dei database. Ogni scope ha la sua `QuerySession`, che esegue le query costruite con le mappe. Registra `services.AddZenzeTableMaps(...)` e inietta `TableMapFactory` per applicare lo schema registrato e il suo resolver senza ORM. Costruendo le mappe direttamente, passa lo schema esplicitamente, per esempio `new OrderTableMap("o", target.Schema)`, dove `target` è il `DatabaseTarget` della registrazione (con la chiave quando prevista).

```csharp
// un servizio che legge gli ordini pagati di un utente con il solo query builder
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

Eseguito con `--mode query` su una cartella generata prima per l'ORM, lo scaffold aggiorna le mappe e le enumerazioni e lascia come sono le cartelle `Entities` e `Crudders`, segnalandolo: cancellale se l'ORM non serve più.

---

## Approfondimento: l'API delle query

Questa sezione presenta il query builder un concetto alla volta: che cos'è una query, come la crei, come diventa l'SQL di un database (il dialetto), come la esegui, e poi ogni parte delle istruzioni.

### Che cos'è una query

Una query è un oggetto che descrive un'istruzione: la crei, aggiungi le sue clausole con i metodi che portano il loro nome (`Select`, `From`, `InnerJoin`, `Where`, `GroupBy`, `Having`, `OrderBy`, `Limit`, `Into`, `Values`, `Update`, `Set`...), e Zenze ne scrive l'SQL solo quando viene eseguita o quando glielo chiedi. Fino a quel momento la query non è legata a nessun database.

I tipi stanno in questi namespace:

```csharp
using Zenze.Queries;               // le query, Query, QuerySession, JoinType, SortDirection, LockWait, OptimizerHint
using Zenze.Queries.Expressions;   // SqlExpression (funzioni, CASE...) e SqlWindow (window function)
using Zenze.Queries.Predicates;    // PredicateCollection, Operator, LikePattern
using Zenze.Providers.MySql;       // MySqlDialect, e le funzioni e gli hint di MySQL e MariaDB (JsonExtract, GroupConcat, OptimizerHint.MaxExecutionTime...)
```

### Creare una query

Una query parte dal suo tipo (`new SelectQuery()`, `new InsertQuery()`...) oppure da `Query`, con l'istruzione che scrive; le due forme costruiscono la stessa query. Tabelle e colonne si possono scrivere come stringhe (`"o.total"`) o come le mappe generate dallo scaffold (`o.Total`, vedi [La TableMap](#la-tablemap)); i valori diventano sempre parametri, le espressioni vengono scritte così come sono.

```csharp
// le mappe delle tabelle (generate dallo scaffold in Per iniziare)
OrderTableMap o = new("o");
UserTableMap u = new("u");
SessionTableMap s = new("s");

// una query per ogni istruzione, iniziata da Query
SelectQuery recentQuery = Query
    .Select(o.Id, o.Total)
    .From(o)
    .Where(o.Status.EqualTo("new"));

InsertQuery insertQuery = Query
    .InsertInto(u)
    .Value(u.Id, 1)
    .Value(u.Email, "a@x.it");

UpdateQuery updateQuery = Query
    .Update(o)
    .Set(o.Status, "paid")
    .Where(o.Id.EqualTo(42));

DeleteQuery deleteQuery = Query
    .DeleteFrom(s)
    .Where(s.Active.EqualTo(false));

// la stessa SELECT iniziata dal suo tipo
SelectQuery sameQuery = new SelectQuery()
    .Select(o.Id, o.Total)
    .From(o)
    .Where(o.Status.EqualTo("new"));
```

Se la tua applicazione ha già un suo tipo `Query`, qualifica uno dei due o usa un alias (`using ZenzeQuery = Zenze.Queries.Query;`).

I metodi registrano solo quello che passi e controllano subito i loro argomenti; i nomi delle tabelle e delle colonne mappate e le sequenze (gli elementi di `Rows`, le liste di `In`, le collezioni di condizioni) vengono letti quando la query viene costruita.

### Il dialetto: da una query all'SQL di un database

Ogni database scrive l'SQL a modo suo: virgolette, paginazione, funzioni, upsert, lock. L'oggetto che sa come farlo è il dialetto, uno per database, dal suo pacchetto: `MySqlDialect.Instance` (Zenze.Providers.MySql), `MariaDbDialect.Instance` (Zenze.Providers.MariaDb), `PostgreSqlDialect.Instance` (Zenze.Providers.PostgreSql), `SqliteDialect.Instance` (Zenze.Providers.Sqlite). Una query riceve il dialetto solo quando viene trasformata in SQL, quindi lo stesso oggetto query può essere scritto per database diversi.

Per vedere l'SQL di una query senza eseguirla, passa un dialetto a `GetQuery`: restituisce il testo e i suoi parametri.

```csharp
SelectQuery italiansQuery = Query
    .Select("id", "email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("country", "IT"));

// la stessa query scritta per due database
// SELECT `id`, `email` FROM `users` WHERE `country` = @p0
(string mySql, Dictionary<string, object?> parameters) = italiansQuery.GetQuery(MySqlDialect.Instance);
(string postgreSql, _) = italiansQuery.GetQuery(PostgreSqlDialect.Instance);   // SELECT "id", "email" FROM "users" WHERE "country" = @p0
```

Il testo è su una riga, come viene eseguito e come compare nei log. Per leggere una query lunga, chiedi `QueryFormat.Indented`: una clausola per riga e le sottoquery rientrate. Cambia solo l'impaginazione, l'SQL e i parametri sono gli stessi, quindi le query eseguite da Zenze restano compatte.

```csharp
SelectQuery paidQuery = Query
    .Select("p.order_id")
    .From("payments", "p");

SelectQuery ordersQuery = Query
    .Select("o.id", "o.total")
    .From("orders", "o")
    .InnerJoin(("users", "u"), "id", "o.user_id")
    .Where(new PredicateCollection().AddComparison("o.id", paidQuery, Operator.In))
    .OrderBy("o.id");

// SELECT `o`.`id`, `o`.`total`
// FROM `orders` AS `o`
// INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id`
// WHERE `o`.`id` IN (
//     SELECT `p`.`order_id`
//     FROM `payments` AS `p`
// )
// ORDER BY `o`.`id` ASC
(string indented, _) = ordersQuery.GetQuery(MySqlDialect.Instance, QueryFormat.Indented);
```

### Eseguire una query

Una query viene eseguita su una `QuerySession`: una sessione con una connessione e il suo dialetto, che scrive la query con quel dialetto e la esegue. In un'applicazione la sessione di ogni richiesta arriva dalla dependency injection (vedi [Registra Zenze](#3-registra-zenze)); fuori la crei su una data source e un dialetto.

```csharp
// una sessione su una data source MySQL, con il dialetto MySQL
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using QuerySession session = new(dataSource, MySqlDialect.Instance);

// righe lette con una funzione, uno scalare, un comando che modifica righe
SelectQuery emailsQuery = Query
    .Select("email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("country", "IT"));
List<string> emails = await session.GetRowsAsync(emailsQuery, reader => reader.GetString(0));

SelectQuery countQuery = new SelectQuery()
    .SelectCount()
    .From("users");
long users = await session.GetScalarAsync<long>(countQuery);

UpdateQuery closeQuery = Query
    .Update("sessions")
    .Set("active", false)
    .Where(new PredicateCollection().AddComparison("user_id", 7));
int closed = await session.ExecuteAsync(closeQuery);
```

La sessione legge una query anche con `GetReaderAsync`, `GetDataTableAsync`, `GetDataSetAsync` e `GetDataRowViewAsync`, e `session.Dialect` è il dialetto con cui scrive. Per ramificare sul database, `session.Provider` è `DatabaseProvider.MySql`, `MariaDb`, `PostgreSql` o `Sqlite` (`Other` per i dialetti di altri pacchetti): `if (session.Provider == DatabaseProvider.PostgreSql)`.

### SELECT

```csharp
// i modi di scrivere le colonne di una SELECT, sugli ordini uniti ai loro utenti
OrderTableMap o = new("o");
UserTableMap u = new("u");

SelectQuery query = new SelectQuery()
    .Select(o.Id, o.Total.As("amount"))                 // colonne mappate, con un alias dove serve
    .Select("o.code")                                   // colonne per nome
    .Select(("o.created_at", "created"))                // colonne per nome, con un alias
    .Select(SqlExpression.Upper("u.name").As("name"))   // espressioni
    .SelectAllColumns(u)                                // u.*
    .SelectRaw("NOW() AS now")                          // testo grezzo, scritto così com'è
    .Select(SqlExpression.Value(42).As("answer"))       // un parametro come colonna
    .From(o)
    .InnerJoin(u, u.Id, o.UserId)
    .Distinct()
    .OrderBy("o.created_at", SortDirection.Descending)
    .Limit(20)
    .Offset(40);
```

`SelectCount()` aggiunge `COUNT(*)` alle colonne. `Clone()` copia una query; `CreateCountQuery()` la trasforma nel suo conteggio (`SELECT COUNT(*) FROM ...`, oppure su una tabella derivata quando DISTINCT, GROUP BY o UNION cambiano le righe).

### Condizioni

Una condizione è una `PredicateCollection`: una o più condizioni unite da `AND` e `OR`, che Zenze scrive con i loro parametri. Lo stesso oggetto va ovunque l'SQL prenda una condizione:

| Dove | Codice |
|---|---|
| `WHERE` di SELECT, UPDATE, DELETE | `query.Where(condition)`, `Where(w => w.Add...(...))` |
| `HAVING` | `query.Having(condition)`, `Having(h => h.Add...(...))` |
| `ON` di una join | `query.InnerJoin(u, condition)`, e le altre join |
| `CASE WHEN` | `SqlExpression.Case().When(condition, result)`, `SqlExpression.If(condition, whenTrue, whenFalse)` |
| Crudder | `SelectWhereAsync(condition)`, `CountWhereAsync(condition)`, `DeleteWhereAsync(condition)`... |

#### Creare una condizione

Una condizione si crea in uno di due modi, che costruiscono lo stesso oggetto:

- **Da una colonna.** Una colonna mappata (`o.Status`) o un'espressione (`SqlExpression.Lower("u.email")`) ha un metodo per ogni operatore SQL, che restituisce una condizione nuova: `o.Status.EqualTo("paid")`. Ogni chiamata restituisce una collezione nuova: per unire due condizioni aggiungi una all'altra (`a.AddAnd(b)`, che modifica `a`) o aggiungile a una collezione padre (`new PredicateCollection().Add(a).AddAnd(b)`, che lascia `a` e `b` come sono). È la forma per le condizioni che conosci quando scrivi il codice. Su una colonna di una mappa generata il valore deve avere il tipo della colonna, quindi `o.Total.GreaterThan("abc")` non compila, e un'enumerazione viene scritta come il suo testo: `u.Status.EqualTo(UserEnums.Status.Active)`, anche in `SqlExpression.Case(u.Status).When(...)`. Una colonna che accetta NULL si confronta con valori e colonne del suo tipo senza NULL (una foreign key `int?` con una chiave `int`, un `int[]` in `In`). Una colonna per nome o un'espressione senza tipo (`SqlExpression.Column("o.total")`, una funzione, `SqlExpression.Value(x)`) accetta qualsiasi valore, senza il controllo del tipo e la conversione; `.As<T>()` dà un tipo a un'espressione, ad esempio `SqlExpression.Sum(o.Total).As<decimal>().GreaterThan(1000m)`.
- **Da una collezione vuota.** `new PredicateCollection()` è vuota; ogni metodo `Add...` le aggiunge una condizione, unita alla precedente con `AND`, o con `OR` nella sua variante `...Or`, e restituisce la stessa collezione, così le chiamate si possono concatenare. La colonna può essere un nome (`"o.status"`) o una mappa (`o.Status`). È la forma per le condizioni costruite un pezzo alla volta, come i filtri di una richiesta, e per ciò che non ha un metodo sulla colonna: il confronto tra due colonne (`AddRelation`), `EXISTS`, l'SQL scritto a mano.

```csharp
OrderTableMap o = new("o");

// la stessa condizione nelle due forme: o.status = @p0 AND o.total > @p1
PredicateCollection fromColumns = o.Status.EqualTo("paid").AddAnd(o.Total.GreaterThan(100));

PredicateCollection fromCollection = new PredicateCollection()
    .AddComparison(o.Status, "paid")
    .AddComparison(o.Total, 100, Operator.GreaterThan);

// l'una o l'altra va nel WHERE di una query
SelectQuery paidQuery = Query
    .Select(o.Id)
    .From(o)
    .Where(fromColumns);
```

#### Le condizioni di una colonna

| Codice | SQL (MySQL) |
|---|---|
| `o.Status.EqualTo("paid")` | `o.status = @p0` |
| `o.Status.NotEqualTo("paid")` | `o.status <> @p0` |
| `o.Total.GreaterThan(100)` | `o.total > @p0` |
| `o.Total.GreaterThanOrEqualTo(100)` | `o.total >= @p0` |
| `o.Total.LessThan(100)` | `o.total < @p0` |
| `o.Total.LessThanOrEqualTo(100)` | `o.total <= @p0` |
| `o.Id.In(new[] { 1, 2, 3 })` | `o.id IN (@p0, @p1, @p2)` |
| `o.Id.NotIn(paymentsQuery)` | `o.id NOT IN (SELECT ...)` |
| `o.Code.Like("X%")` | `o.code LIKE @p0` |
| `o.Code.NotLike("X!%%", '!')` | `o.code NOT LIKE @p0 ESCAPE '!'` |
| `o.CreatedAt.Between(from, to)` | `o.created_at BETWEEN @p0 AND @p1` |
| `o.CreatedAt.NotBetween(from, to)` | `o.created_at NOT BETWEEN @p0 AND @p1` |
| `o.DeletedAt.IsNull()` | `o.deleted_at IS NULL` |
| `o.DeletedAt.IsNotNull()` | `o.deleted_at IS NOT NULL` |

#### I metodi di una collezione

| Codice | SQL (MySQL) |
|---|---|
| `AddComparison("o.status", "paid")` | `o.status = @p0` |
| `AddComparison("o.total", 100, Operator.GreaterThanOrEqual)` | `o.total >= @p0` |
| `AddComparison("o.id", new[] { 1, 2, 3 }, Operator.In)` | `o.id IN (@p0, @p1, @p2)` |
| `AddComparison("o.id", paymentsQuery, Operator.In)` | `o.id IN (SELECT p.order_id FROM payments AS p)` |
| `AddBetween("o.created_at", from, to)` | `o.created_at BETWEEN @p0 AND @p1` |
| `AddIsNull("o.deleted_at")` | `o.deleted_at IS NULL` |
| `AddLike("u.name", "%50\\%%", '\\')` | `u.name LIKE @p0 ESCAPE '\\'` |
| `AddRelation("o.user_id", "u.id")` | `o.user_id = u.id` |
| `AddExists(paymentsQuery)` | `EXISTS (SELECT p.order_id FROM payments AS p)` |
| `AddRaw("o.total > o.paid")` | `o.total > o.paid` |
| `AddNested(condition)` | `(...)`, vedi sotto |

Ogni metodo che prende una colonna la prende come nome o come mappa; con una colonna di una mappa generata il valore deve avere il suo tipo, come nella forma per colonna. `AddRelation` e le join confrontano due colonne senza controllarne i tipi; `a.EqualTo(b)` su due colonne tipizzate controlla che abbiano lo stesso tipo (o lo stesso tipo con e senza NULL). Ogni metodo ha una variante `...Or`, unita alla condizione precedente con `OR`, e una variante `...And`, uguale al metodo; `AddNotLike`, `AddNotBetween`, `AddIsNotNull` e `AddNotExists` completano l'elenco. Con `LikePattern.Escape` e un carattere di escape, i `%` e `_` di un testo cercato dall'utente valgono come testo, non come caratteri jolly.

L'operatore di `AddComparison` è un valore dell'enum `Operator`, `Equals` se omesso (`AddRelation`, che confronta due colonne, prende gli operatori di confronto e `Like`/`NotLike`, e rifiuta gli altri); ognuno ha il suo metodo nella forma per colonna:

| `Operator` | SQL (MySQL) | Forma per colonna | Valore |
|---|---|---|---|
| `Equals` | `o.total = @p0` | `EqualTo` | un valore: con `null` la condizione non è mai vera, usa `IsNull` |
| `NotEquals` | `o.total <> @p0` | `NotEqualTo` | un valore |
| `GreaterThan` | `o.total > @p0` | `GreaterThan` | un valore |
| `GreaterThanOrEqual` | `o.total >= @p0` | `GreaterThanOrEqualTo` | un valore |
| `LessThan` | `o.total < @p0` | `LessThan` | un valore |
| `LessThanOrEqual` | `o.total <= @p0` | `LessThanOrEqualTo` | un valore |
| `Like` | `o.code LIKE @p0` | `Like` | un pattern, con `%` e `_` |
| `NotLike` | `o.code NOT LIKE @p0` | `NotLike` | un pattern |
| `In` | `o.id IN (@p0, @p1, @p2)` | `In` | una lista (un parametro per elemento; una lista vuota dà `1 = 0`, mai vera), una query o un valore singolo |
| `NotIn` | `o.id NOT IN (@p0, @p1, @p2)` | `NotIn` | come `In`; una lista vuota dà `1 = 1`, sempre vera, e con un `NULL` nella lista non è mai vera |
| `IsNull` | `o.deleted_at IS NULL` | `IsNull` | nessuno: il valore viene ignorato |
| `IsNotNull` | `o.deleted_at IS NOT NULL` | `IsNotNull` | nessuno: il valore viene ignorato |

#### AND, OR e parentesi

I metodi `Add...` scrivono le condizioni in ordine, senza parentesi, e l'SQL valuta `AND` prima di `OR`. Per raggruppare delle condizioni aggiungi una collezione con `Add`, `AddAnd` o `AddOr`: va tra parentesi quando ha più di una condizione, e una condizione sola viene aggiunta così com'è. `AddNested`, `AddNestedAnd` e `AddNestedOr` fanno lo stesso, ma sempre tra parentesi. Per unire due collezioni aggiungile a una collezione padre, come mostra la tabella: `new PredicateCollection().Add(a).AddAnd(b)`.

Nella tabella `a`, `b`, `c` e `d` sono quattro condizioni: `a` è `o.status = @p0`, `b` è `o.total > @p1`, `c` è `u.country = @p2`, `d` è `o.deleted_at IS NULL`.

| SQL | Dalle colonne | Da una collezione |
|---|---|---|
| `a AND b` | `a.AddAnd(b)` | `.AddComparison("o.status", "paid").AddComparison("o.total", 100, Operator.GreaterThan)` |
| `a OR b` | `a.AddOr(b)` | `.AddComparison("o.status", "paid").AddComparisonOr("o.total", 100, Operator.GreaterThan)` |
| `a AND b AND c` | `a.AddAnd(b).AddAnd(c)` | tre `Add...` di seguito |
| `(a OR b) AND c` | `new PredicateCollection().Add(a.AddOr(b)).AddAnd(c)` | `.AddNested(a.AddOr(b)).AddComparison("u.country", "IT")` |
| `a AND (b OR c)` | `a.AddAnd(b.AddOr(c))` | `.AddComparison("o.status", "paid").AddNested(b.AddOr(c))` |
| `(a AND b) OR (c AND d)` | `new PredicateCollection().Add(a.AddAnd(b)).AddOr(c.AddAnd(d))` | `.AddNested(a.AddAnd(b)).AddNestedOr(c.AddAnd(d))` |
| `a OR b AND c`, cioè `a OR (b AND c)` | `a.AddOr(b.AddAnd(c))` | `.AddComparison("o.status", "paid").AddComparisonOr("o.total", 100, Operator.GreaterThan).AddComparison("u.country", "IT")` |

L'ultima riga è quella a cui fare attenzione: metodi `Add...` che mescolano `AND` e `OR` senza `AddNested` seguono la precedenza dell'SQL, non l'ordine delle chiamate.

#### Aggiungere condizioni a una query

Una query parte con una condizione vuota per il suo `WHERE` e una per il suo `HAVING`: `GetWhere()` e `GetHaving()` le restituiscono, per aggiungere condizioni con i metodi `Add...`. `Where(condition)` e `Having(condition)` impostano la condizione della query: una seconda chiamata sostituisce la prima, e una condizione vuota (`Where(new PredicateCollection())`) la toglie. Per unire delle condizioni costruisci quella che vuoi e passala una volta sola: `.Where(new PredicateCollection().Add(a).AddAnd(b))`. La query tiene la collezione che passi, non una copia: dopo `Where(condition)`, `GetWhere()` restituisce quello stesso oggetto, quindi aggiungerci qualcosa cambia `condition`. `Where(w => ...)` e `Having(h => ...)` impostano la condizione senza uscire dalla catena: la funzione riceve la condizione attuale e restituisce quella da usare, ad esempio `.Where(w => w.AddComparison("o.status", "paid").AddIsNull("o.deleted_at"))`. Una condizione vuota non scrive il `WHERE`. Le condizioni vengono lette quando la query viene costruita, quindi si scrivono anche quelle aggiunte dopo alla condizione della query (quella passata o quella di `GetWhere()`).

```csharp
// i filtri di una richiesta, aggiunti solo se presenti
string? status = "paid";
string? search = "50%";

SelectQuery query = new SelectQuery()
    .Select("o.id")
    .From("orders", "o")
    .InnerJoin(("users", "u"), "id", "o.user_id");
PredicateCollection where = query.GetWhere();
if (status != null) where.AddComparison("o.status", status);
if (search != null) where.AddLike("u.name", $"%{LikePattern.Escape(search, '\\')}%", '\\');
where.AddIsNull("o.deleted_at");
```

### Join

Una join prende la tabella, per mappa o per nome con il suo alias, e la condizione: due colonne, oppure una collezione di condizioni per tutto il resto.

```csharp
OrderTableMap o = new("o");
UserTableMap u = new("u");

// gli ordini con il loro cliente e, se ci sono, i loro pagamenti
SelectQuery query = Query
    .Select(o.Id, u.Email)
    .From(o)
    .InnerJoin(u, u.Id, o.UserId)
    .LeftJoin(("payments", "p"), "order_id", "o.id");
```

| Codice | SQL (MySQL) |
|---|---|
| `InnerJoin(u, u.Id, o.UserId)` | `INNER JOIN users AS u ON u.id = o.user_id` |
| `InnerJoin(("users", "u"), "id", "o.user_id")` | `INNER JOIN users AS u ON u.id = o.user_id` |
| `LeftJoin(("payments", "p"), "order_id", "o.id")` | `LEFT JOIN payments AS p ON p.order_id = o.id` |
| `RightJoin(("payments", "p"), "order_id", "o.id")` | `RIGHT JOIN payments AS p ON p.order_id = o.id` |
| `Join(JoinType.Left, ("payments", "p"), new PredicateCollection().AddRelation("p.order_id", "o.id").AddComparison("p.amount", 0, Operator.GreaterThan))` | `LEFT JOIN payments AS p ON p.order_id = o.id AND p.amount > @p0` |
| `CrossJoin(("calendar", "d"))` | `CROSS JOIN calendar AS d` |
| `InnerJoin((totalsQuery, "t"), "user_id", "o.user_id")` | `INNER JOIN (SELECT user_id FROM orders) AS t ON t.user_id = o.user_id` |
| `InnerJoin(("users", "u"), "id", "o.user_id").AddTableHint("u", IndexHint.Force("idx_users").ForJoin())` | `INNER JOIN users AS u FORCE INDEX FOR JOIN (idx_users) ON u.id = o.user_id` |

`FullJoin` scrive `FULL JOIN` su PostgreSQL e SQLite (MySQL e MariaDB non lo hanno). `totalsQuery` è una qualsiasi `SelectQuery`, usata come tabella derivata. Gli index hint (`IndexHint.Use`, `Force`, `Ignore` di `Zenze.Providers.MySql`) si aggiungono a una tabella della query, in `From` o in una join, con `AddTableHint("o", IndexHint.Force("idx_users"))` (per alias, nome o mappa); esistono solo su MySQL e MariaDB.

### Espressioni e funzioni

Le espressioni vanno dove va una colonna: in `Select` (con `As` per l'alias), `Where`, `GroupBy`, `OrderBy`, `Set`. I loro argomenti possono essere nomi di colonne, colonne mappate o altre espressioni; i valori diventano parametri. Nell'aritmetica (`Add`, `Subtract`, `Multiply`, `Divide`) una stringa è il nome di una colonna e un numero è un parametro: `Add("o.total", "o.paid")` somma due colonne e `Add("o.total", 10)` somma un parametro; un valore di un altro tipo non compila.

```csharp
OrderTableMap o = new("o");

// il totale degli ordini di ogni utente, arrotondato
SelectQuery query = Query
    .Select(o.UserId, SqlExpression.Round(SqlExpression.Sum(o.Total), 2).As("total"))
    .From(o)
    .GroupBy(o.UserId);
```

| Codice | SQL (MySQL) |
|---|---|
| `SqlExpression.Count()` | `COUNT(*)` |
| `SqlExpression.Count("o.id", distinct: true)` | `COUNT(DISTINCT o.id)` |
| `SqlExpression.Sum("o.total")` | `SUM(o.total)` |
| `SqlExpression.Avg("o.total")` | `AVG(o.total)` |
| `SqlExpression.Min("o.total"), SqlExpression.Max("o.total")` | `MIN(o.total), MAX(o.total)` |
| `SqlExpression.Upper("u.name"), SqlExpression.Lower("u.name")` | `UPPER(u.name), LOWER(u.name)` |
| `SqlExpression.Trim("u.name")` | `TRIM(u.name)` |
| `SqlExpression.Length("u.name")` | `CHAR_LENGTH(u.name)` |
| `SqlExpression.Substring("u.name", 1, 3)` | `SUBSTRING(u.name, 1, 3)` |
| `SqlExpression.Concat("u.name", "u.surname")` | `CONCAT(u.name, u.surname)` |
| `SqlExpression.Concat(SqlExpression.Column("u.name"), SqlExpression.Value(" "), SqlExpression.Column("u.surname"))` | `CONCAT(u.name, @p0, u.surname)` |
| `SqlExpression.Coalesce("u.nickname", "anonymous")` | `COALESCE(u.nickname, @p0)` |
| `SqlExpression.NullIf("o.code", "")` | `NULLIF(o.code, @p0)` |
| `SqlExpression.Round("o.total", 2)` | `ROUND(o.total, 2)` |
| `SqlExpression.Abs("o.total")` | `ABS(o.total)` |
| `SqlExpression.Mod("o.id", 2)` | `MOD(o.id, @p0)` |
| `SqlExpression.CurrentDate(), SqlExpression.CurrentTimestamp()` | `CURRENT_DATE, CURRENT_TIMESTAMP` |
| `SqlExpression.Cast("o.total", "DECIMAL(10, 2)")` | `CAST(o.total AS DECIMAL(10, 2))` |
| `SqlExpression.Year("o.created_at")`, `Month`, `Day`, `Hour`, `Minute`, `Second` | `YEAR(o.created_at)` in MySQL e MariaDB, `CAST(EXTRACT(YEAR FROM o.created_at) AS integer)` in PostgreSQL, `CAST(strftime('%Y', o.created_at) AS INTEGER)` in SQLite |
| `SqlExpression.Cast("o.id", SqlDataType.Text)` | `CAST(o.id AS CHAR)` in MySQL e MariaDB, `CAST(o.id AS text)` in PostgreSQL, `CAST(o.id AS TEXT)` in SQLite |
| `SqlExpression.Multiply("i.price", "i.qty")` | `i.price * i.qty` |
| `SqlExpression.Add("o.total", 10)` | `o.total + @p0` |
| `SqlExpression.Subtract("o.total", "o.paid")` | `o.total - o.paid` |
| `SqlExpression.Divide(SqlExpression.Add("o.total", 10), 2)` | `(o.total + @p0) / @p1` |
| `SqlExpression.Case().When(w => w.AddComparison("o.total", 100, Operator.GreaterThan), "big").Else("small")` | `CASE WHEN o.total > @p0 THEN @p1 ELSE @p2 END` |
| `SqlExpression.Case("o.status").When("paid", 1).Else(0)` | `CASE o.status WHEN @p0 THEN @p1 ELSE @p2 END` |
| `SqlExpression.If(o.Total.GreaterThan(100), "big", "small")` | `CASE WHEN o.total > @p0 THEN @p1 ELSE @p2 END` |
| `SqlExpression.Func("my_schema.my_function", SqlExpression.Column("o.id"), SqlExpression.Value(1))` | `my_schema.my_function(o.id, @p0)` |
| `SqlExpression.Column("o.total")` | `o.total` |
| `SqlExpression.Value(3)` | `@p0` |
| `SqlExpression.Int(3)` | `3`, un intero scritto come letterale: nessun parametro, ad esempio per un lungo elenco `IN` o per l'ancora di una CTE ricorsiva |
| `SqlExpression.Raw("NOW()")` | `NOW()` |
| `SqlExpression.Subquery(query)` | `(SELECT ...)`, una select usata come valore |

Le parti di una data restituiscono un intero su ogni database. `SqlDataType` (`Text`, `Integer`, `Decimal`, `Date`, `DateTime`) converte a un tipo che hanno tutti i database, scritto con il suo nome: `CHAR`, `SIGNED`, `DECIMAL(65, 30)`, `DATE` e `DATETIME` in MySQL e MariaDB; `text`, `bigint`, `numeric`, `date` e `timestamp` in PostgreSQL; `TEXT`, `INTEGER` e `NUMERIC` in SQLite, che scrive date e timestamp con `date(x)` e `datetime(x)`. Il cast con un nome di tipo scritto a mano, `Cast("o.total", "DECIMAL(10, 2)")`, resta per i tipi che ha un solo database.

Una sottoquery in SELECT o in WHERE può riferirsi all'alias della query esterna nominando le sue colonne con esso (`AddRelation("r.task_id", "t.task_id")` dentro una sottoquery di una query su `task AS t`).

Gli argomenti di funzioni, operazioni, `CASE` e finestre sono espressioni: una colonna, una funzione, un valore, un'operazione. Una select è un'espressione solo attraverso `SqlExpression.Subquery(query)`, che la scrive tra parentesi: `SqlExpression.Func("COALESCE", SqlExpression.Subquery(latestQuery), SqlExpression.Value(0))`. La query deve restituire una colonna, e al più una riga dove il database lo richiede.

Il dialetto scrive ogni funzione nella sua sintassi (ad esempio `CONCAT(a, b)` di MySQL su PostgreSQL è `(a || b)`); l'aritmetica annidata prende le sue parentesi. I pacchetti dei database aggiungono le loro funzioni, come membri statici: `SqlExpression.JsonExtract("data", "$.city")`, `SqlExpression.GroupConcat("name", distinct: true).OrderBy("name").Separator(", ")`, `SqlExpression.DateFormat(...)` (MySQL, MariaDB).

### Window function

Una window function è un'espressione con `Over` e una finestra costruita con `SqlWindow`; le funzioni che esistono solo con una finestra si chiamano `...Over`.

```csharp
OrderTableMap o = new("o");

// ogni ordine con la sua posizione tra gli ordini del suo utente, dal più recente
SelectQuery query = Query
    .Select(o.Id, SqlExpression.RowNumberOver(SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at", SortDirection.Descending)).As("position"))
    .From(o);
```

| Codice | SQL (MySQL) |
|---|---|
| `SqlExpression.Sum("o.total").Over(SqlWindow.PartitionBy("o.user_id"))` | `SUM(o.total) OVER (PARTITION BY o.user_id)` |
| `SqlExpression.RowNumberOver(SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at", SortDirection.Descending))` | `ROW_NUMBER() OVER (PARTITION BY o.user_id ORDER BY o.created_at DESC)` |
| `SqlExpression.RankOver(SqlWindow.OrderBy("o.total", SortDirection.Descending))` | `RANK() OVER (ORDER BY o.total DESC)` |
| `SqlExpression.DenseRankOver(SqlWindow.OrderBy("o.total"))` | `DENSE_RANK() OVER (ORDER BY o.total ASC)` |
| `SqlExpression.NtileOver(4, SqlWindow.OrderBy("o.total"))` | `NTILE(4) OVER (ORDER BY o.total ASC)` |
| `SqlExpression.LagOver("o.total", SqlWindow.OrderBy("o.created_at"))` | `LAG(o.total, 1) OVER (ORDER BY o.created_at ASC)` |
| `SqlExpression.LeadOver("o.total", SqlWindow.OrderBy("o.created_at"), 2, 0)` | `LEAD(o.total, 2, @p0) OVER (ORDER BY o.created_at ASC)` |
| `SqlExpression.FirstValueOver("o.total", SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at"))` | `FIRST_VALUE(o.total) OVER (PARTITION BY o.user_id ORDER BY o.created_at ASC)` |
| `SqlExpression.NthValueOver("o.total", 2, SqlWindow.OrderBy("o.created_at"))` | `NTH_VALUE(o.total, 2) OVER (ORDER BY o.created_at ASC)` |
| `SqlExpression.Sum("o.total").Over(SqlWindow.OrderBy("o.created_at").Rows(WindowFrameBound.UnboundedPreceding, WindowFrameBound.CurrentRow))` | `SUM(o.total) OVER (ORDER BY o.created_at ASC ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)` |

### Raggruppamenti e operazioni sugli insiemi

```csharp
// il totale degli ordini di ogni utente, con il totale di tutti gli utenti (ROLLUP) e solo sopra 1000
SelectQuery totalsQuery = new SelectQuery()
    .Select("o.user_id")
    .Select(SqlExpression.Sum("o.total").As("total"))
    .From("orders", "o")
    .GroupBy("o.user_id")
    .WithRollup();   // WITH ROLLUP (MySQL) / ROLLUP (...) (PostgreSQL)
totalsQuery.GetHaving().AddComparison(SqlExpression.Sum("o.total"), 1000, Operator.GreaterThan);

// PostgreSQL: più raggruppamenti in una query, e quali righe sono i totali
SelectQuery setsQuery = new SelectQuery()
    .Select("status", "user_id")
    .Select(SqlExpression.Sum("total").As("total"), SqlExpression.Grouping("status").As("is_total"))
    .From("orders")
    .GroupingSets(["status", "user_id"], ["status"], []);   // oppure WithCube()

// operazioni sugli insiemi: le righe di due query con le stesse colonne
SelectQuery paidQuery = new SelectQuery()
    .Select("id")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("status", "paid"));

SelectQuery shippedQuery = new SelectQuery()
    .Select("id")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("status", "shipped"));
paidQuery.UnionAll(shippedQuery);   // anche Union, Intersect, IntersectAll, Except, ExceptAll
```

### CTE

```csharp
// una CTE: gli ordini dal 1° novembre 2026, letti come la tabella "recent"
SelectQuery recentQuery = new SelectQuery()
    .Select("id", "total")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("created_at", new DateTime(2026, 11, 1), Operator.GreaterThanOrEqual));

SelectQuery bigQuery = new SelectQuery()
    .Select("r.id")
    .With("recent", recentQuery)
    .From("recent", "r")
    .Where(new PredicateCollection().AddComparison("r.total", 100, Operator.GreaterThan));

// una CTE ricorsiva: una categoria e tutte le categorie che stanno sotto
SelectQuery anchorQuery = new SelectQuery()
    .Select("id", "parent_id")
    .From("categories")
    .Where(new PredicateCollection().AddComparison("id", 7));

SelectQuery stepQuery = new SelectQuery()
    .Select("c.id", "c.parent_id")
    .From("categories", "c")
    .InnerJoin(("tree", "t"), "id", "c.parent_id");

SelectQuery treeQuery = new SelectQuery()
    .Select("id")
    .WithRecursive("tree", anchorQuery.UnionAll(stepQuery), "id", "parent_id")
    .From("tree");
```

### INSERT, UPDATE, DELETE

```csharp
UserTableMap u = new("u");
OrderTableMap o = new("o");

// due righe; le colonne della seconda riga possono essere in qualsiasi ordine
InsertQuery usersQuery = new InsertQuery()
    .Into(u)
    .Value(u.Id, 1)
    .Value(u.Email, "a@x.it")
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp())
    .NextRow()
    .Value(u.Email, "b@x.it")
    .Value(u.Id, 2)
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp());

// una riga per ogni elemento di una lista
List<Order> newOrders = [new() { Id = 10, Total = 20m }, new() { Id = 11, Total = 35m }];

InsertQuery ordersQuery = new InsertQuery()
    .Into(o)
    .Rows(newOrders, (row, order) => row.Value(o.Id, order.Id).Value(o.Total, order.Total));

// le righe di una query: INSERT INTO archive (id, email) SELECT ...
SelectQuery oldUsersQuery = new SelectQuery()
    .Select("id", "email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("created_at", new DateTime(2020, 1, 1), Operator.LessThan));

InsertQuery archiveQuery = new InsertQuery()
    .Into("archive")
    .Select(oldUsersQuery, "id", "email");

// un conflitto su una chiave univoca: si aggiorna la riga esistente (upsert), oppure la si tiene
InsertQuery upsertQuery = new InsertQuery()
    .Into("users")
    .Values(("id", 1), ("email", "a@x.it"))
    .OnConflictUpdate(["id"], "email");

InsertQuery ignoreQuery = new InsertQuery()
    .Into("users")
    .Values(("id", 1), ("email", "a@x.it"))
    .OnConflictIgnore();

// salta le righe che il database rifiuta, come lo fa il database: INSERT IGNORE (MySQL, MariaDB), INSERT OR IGNORE (SQLite), ON CONFLICT DO NOTHING (PostgreSQL)
InsertQuery skipQuery = new InsertQuery()
    .Into("users")
    .Values(("id", 1), ("email", "a@x.it"))
    .Ignore();

// le colonne della riga inserita, rilette (PostgreSQL, MariaDB, SQLite)
InsertQuery returningQuery = new InsertQuery()
    .Into("users")
    .Values(("email", "c@x.it"))
    .Returning("id");

// UPDATE e DELETE con le loro condizioni
UpdateQuery payQuery = new UpdateQuery()
    .Update("orders")
    .Set("status", "paid")
    .Set("updated_at", SqlExpression.CurrentTimestamp())
    .Where(new PredicateCollection().AddComparison("id", 10));

DeleteQuery cleanupQuery = new DeleteQuery()
    .From("sessions")
    .Where(new PredicateCollection().AddComparison("active", false));
```

Ogni valore di un INSERT sta accanto alla sua colonna: `Value(colonna, valore)` per una colonna di una mappa generata, che accetta solo un valore del suo tipo, oppure `Values(("nome", valore), ...)` per le colonne per nome. La prima riga decide le colonne; `NextRow()` inizia un'altra riga, che deve avere le stesse colonne, in qualsiasi ordine: una riga con una colonna in più o in meno viene rifiutata quando la query viene costruita. `Rows(elementi, (riga, elemento) => riga.Value(...))` aggiunge una riga per ogni elemento di una sequenza, dopo le righe aggiunte prima (`Rows(elementi, elemento => [("nome", valore), ...])` con le colonne per nome); la sequenza viene letta quando la query viene costruita, e un `Value` o un `Values` dopo di lei apre una riga nuova. In un UPDATE, `Set(colonna, valore)` controlla il tipo allo stesso modo. `INSERT ... SELECT` indica le sue colonne in `Select(query, colonne)`.

Un UPDATE o un DELETE senza condizioni viene rifiutato, a meno che tu non chiami `WithoutWhere()`. Su MySQL e MariaDB possono unire altre tabelle e usare `OrderBy` e `Limit`.

L'upsert lo scrive il dialetto: `ON DUPLICATE KEY UPDATE c = new.c` (MySQL 8.0.19+), `ON DUPLICATE KEY UPDATE c = VALUES(c)` (MariaDB), `ON CONFLICT (key) DO UPDATE SET c = EXCLUDED.c` (PostgreSQL e SQLite; su SQLite un `INSERT ... SELECT` con la clausola di conflitto legge la query come sottoquery, `SELECT * FROM (...) WHERE TRUE`, perché SQLite leggerebbe l'`ON` di `ON CONFLICT` come condizione di una join). `OnConflictIgnore()` salta solo i conflitti di chiave unica su ogni database; `Ignore()` usa la forma nativa del database, con il suo significato (vedi le varianti `Ignore` del crudder), e sull'UPDATE si scrive `UPDATE IGNORE` (MySQL, MariaDB) o `UPDATE OR IGNORE` (SQLite), rifiutato su PostgreSQL.

### Lock, hint e tag

```csharp
// gli ordini da lavorare, bloccati fino alla fine della transazione
SelectQuery query = new SelectQuery()
    .Select("o.id")
    .From("orders", "o")
    .InnerJoin(("users", "u"), "id", "o.user_id")
    .Where(new PredicateCollection().AddComparison("o.status", "new"));
query.ForUpdate(LockWait.SkipLocked);                                                     // FOR UPDATE SKIP LOCKED; anche ForUpdate(), ForShare(LockWait.NoWait)
query.AddHint(OptimizerHint.MaxExecutionTime(1000), OptimizerHint.JoinOrder("o", "u"));   // optimizer hint di MySQL (Zenze.Providers.MySql)
query.AddTag("ReportService.MonthlyTotals");                                              // /* ReportService.MonthlyTotals */ SELECT ...
```

MySQL e MariaDB hanno anche i named lock sulla sessione: `await using MySqlNamedLock? held = await session.AcquireLockAsync("import", TimeSpan.FromSeconds(5));`, oppure `await session.RunLockedAsync("import", TimeSpan.FromSeconds(5), RunImportAsync)` per eseguire un lavoro tenendo il lock (restituisce false se l'attesa scade). Un nome oltre i 64 caratteri, il limite di MySQL, viene sostituito dal suo SHA-256.

Cosa accetta ogni database: vedi [Database e dialetti](#database-e-dialetti).
