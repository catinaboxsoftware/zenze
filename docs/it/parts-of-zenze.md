# Le parti di Zenze: Ado, Queries e Orm

[English](../en/parts-of-zenze.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

Zenze è fatta di tre pacchetti impilati l'uno sull'altro: usa solo la parte che ti serve.

| Pacchetto | Cosa offre |
|---|---|
| **Zenze.Ado** | `IDbSession` / `DbSession`: una connessione e una transazione opzionale per un'unità di lavoro, su qualsiasi driver ADO.NET. Testo SQL con parametri, righe lette con una funzione, scalari, reader, data table e view, batch di comandi, transazioni (`RunInTransactionAsync` si unisce a una transazione esterna). |
| **Zenze.Queries** | Il query builder (`SelectQuery`, `InsertQuery`, `UpdateQuery`, `DeleteQuery`), i dialetti, `QuerySession`, una sessione che esegue anche le query costruite con il suo dialetto, la base delle table map generate (`TableMapBase`, `ColumnMap<T>`) e la registrazione delle sessioni nella dependency injection. |
| **Zenze.Orm** | La base delle entity e dei crudder generati: `EntityBase<TSelf>`, `CrudderBase`, `CrudderFactory`, gli hook e `AddZenzeOrm()` per la dependency injection. |

## Perché usare ciascuna parte

| | **Zenze.Ado** | **Zenze.Queries** | **Zenze.Orm** |
|---|---|---|---|
| Usalo per | eseguire SQL senza il boilerplate di ADO.NET: connessione, comando, parametri, lettura e transazioni in poche righe | costruire query parametrizzate per costruzione, con un'API fluente che segue le clausole dell'SQL | fare il CRUD senza scrivere query |
| Cosa ti toglie | aprire e chiudere connessioni, creare comandi e parametri, ciclare sul reader, gestire commit e rollback | concatenare stringhe SQL, ricordarsi di parametrizzare ogni valore, adattare le differenze tra database | `INSERT`, `UPDATE`, `SELECT` per chiave e rilettura di chiave e default scritti a mano |
| In più | mappatura dei risultati sulle tue classi e sui tuoi record in base al nome delle colonne, con `[ZenzeColumnName]` dove i nomi differiscono | le mappe generate dallo schema controllano nomi di tabelle e colonne e tipi dei dati a compile time, per un SQL più robusto | zero boilerplate scritto a mano: entity, mappe e crudder generati dallo scaffold dal database (database first) |
| Serve | un driver ADO.NET qualsiasi | `Zenze.Ado` e il dialetto del tuo database | `Zenze.Queries` e il codice generato dallo scaffold |
| Scegli questo strato quando | hai già il tuo SQL e vuoi solo meno codice di contorno | vuoi scrivere SQL costruito, sicuro e portabile tra dialetti | vuoi scrivere solo la logica, non le query |

I pacchetti dei database (`Zenze.Providers.MySql`, `Zenze.Providers.MariaDb`, `Zenze.Providers.PostgreSql`, `Zenze.Providers.Sqlite`, `Zenze.Providers.SqlServer`) aggiungono il dialetto, le funzioni specifiche del database (ad esempio `JSON_EXTRACT`, `GROUP_CONCAT`, gli optimizer hint e i named lock di MySQL), e non dipendono da nessun driver: la registrazione con il driver è nei pacchetti che ne portano il nome, come `Zenze.Providers.MySql.MySqlConnector` (vedi [Database e dialetti](databases-and-dialects.md)). Dipendono solo da `Zenze.Queries`: l'ORM è un pacchetto che aggiungi quando lo usi.

I pacchetti delle migrazioni (`Zenze.Migrations.MySql`, `Zenze.Migrations.MariaDb`, `Zenze.Migrations.PostgreSql`, `Zenze.Migrations.Sqlite`, `Zenze.Migrations.SqlServer`) applicano i tuoi script SQL ai database, all'avvio o con `zenze migrate`: vedi [Migrazioni](migrations.md#migrazioni).

I pacchetti ORM di un database (`Zenze.Orm.MySql`, `Zenze.Orm.PostgreSql`, `Zenze.Orm.Sqlite`, `Zenze.Orm.SqlServer`) aggiungono al crudder, come metodi di estensione, ciò che ha solo quel database: `UpdateIgnoreAsync`, `UpdateManyIgnoreAsync`, `DeleteIgnoreAsync`, `DeleteManyIgnoreAsync`, `DeleteWhereIgnoreAsync` e `DeleteAllIgnoreAsync` per MySQL e MariaDB (update con `NotSupportedException` su MariaDB), `UpdateIgnoreAsync` e `UpdateManyIgnoreAsync` per SQLite, `BulkInsertUnnestAsync` per PostgreSQL, `InsertIdentityAsync` per SQL Server. `BulkCopyAsync`, che richiede il `COPY` binario di Npgsql o lo `SqlBulkCopy` di Microsoft.Data.SqlClient, è in `Zenze.Orm.PostgreSql.Npgsql` e in `Zenze.Orm.SqlServer.MicrosoftDataSqlClient`, gli unici pacchetti ORM che dipendono da un driver. Importa solo il namespace del tuo database: quelli Ignore di MySQL e SQLite hanno gli stessi nomi.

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

## Righe in oggetti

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
- **Una riga alla volta.** `GetRowsStreamingAsync`, con gli stessi argomenti, legge le righe con `await foreach` senza tenerle tutte in memoria. Finché il ciclo non finisce la sessione non esegue altro (vedi [Una riga alla volta](parts-of-the-orm.md#una-riga-alla-volta)).
- **Come funziona.** La funzione che legge le righe viene compilata una sola volta per ogni forma del risultato (nomi e tipi delle colonne) e poi riusata, quindi il costo di costruirla si paga una volta sola. Usa gli expression tree, che Native AOT non supporta: lì scrivi la funzione di lettura.
