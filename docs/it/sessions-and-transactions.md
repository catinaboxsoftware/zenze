# Sessioni e transazioni

[English](../en/sessions-and-transactions.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

## La sessione

Una `QuerySession` (una `DbSession` con un dialetto) è un'unità di lavoro: una connessione, aperta dalla data source al primo comando e tenuta finché la sessione non viene chiusa, e al massimo una transazione. In un'applicazione vive per uno scope (ad esempio una richiesta HTTP) e viene chiusa con lui: una transazione rimasta aperta viene annullata e la connessione torna nel pool. Non tenerla in un singleton e non condividerla tra thread.

```csharp
// fuori dalla dependency injection: una sessione su una data source, chiusa quando il lavoro è finito
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using QuerySession session = new(dataSource, MySqlDialect.Instance);
```

Una sessione può anche lavorare su una connessione e una transazione del chiamante (`new DbSession(connection, transaction)`), ad esempio dentro codice che le ha già: in quel caso non apre, non conferma e non annulla mai transazioni. Con una connessione senza transazione (`new DbSession(connection)`) apre transazioni sue su quella connessione, come fa sulla connessione propria.

## Come un crudder sa quale connessione usare

Un crudder non sceglie una connessione: usa la sessione della factory che l'ha creato, e tutti i crudder di una factory condividono la sua sessione, quindi una connessione e una transazione.

```
data source (una per stringa di connessione, per tutta l'applicazione)   il pool di connessioni verso un server
  └─ QuerySession (una per stringa di connessione, in ogni scope)        una connessione, presa alla prima query, e la transazione
       └─ CrudderFactory (una per registrazione, in ogni scope)          la sessione più uno schema di default
            └─ OrderCrudder                                              usa la sessione della factory per ogni query
```

Una `CrudderFactory` riceve il `TableMapFactory` che dà lo schema di default (`new CrudderFactory(session, new TableMapFactory(session, "tenant"))`): i crudder e le mappe che crea senza schema lo prendono (`crudders.Create<OrderCrudder>("o")`); `Create<T>(alias, schema)` e `TableMapFactory.Create<T>(alias, schema)` ne scelgono un altro, anche `null` per il database della connessione.

## Transazioni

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

Un gestore opzionale riceve l'eccezione dell'azione, o di un'azione eseguita prima del commit, dopo l'annullamento e sceglie se rilanciarla; un errore del commit, o di un'azione eseguita dopo di esso, non passa dal gestore, perché non c'è stato nessun annullamento. `BeginTransactionAsync`, `CommitTransactionAsync` e `RollbackTransactionAsync` servono quando la transazione va guidata a mano.

Un crudder apre da sé una transazione solo quando gli serve: l'insert che rilegge la riga con `LAST_INSERT_ID()` su MySQL, le scritture con gli hook, `InsertManyAsync`, `UpdateManyAsync` e `BulkInsertAsync`. Dentro la tua transazione si unisce a quella.

### Livello di isolamento

Senza un livello una transazione ha quello scelto dal driver: repeatable read su MySQL e MariaDB, read committed su PostgreSQL e SQL Server, serializable su SQLite. `RunInTransactionAsync` e `BeginTransactionAsync` ne accettano un altro nelle loro `TransactionOptions`, come `IsolationLevel` di `System.Data`. Con read committed ogni lettura vede ciò che gli altri hanno confermato fino a quel momento; con repeatable read la transazione continua a vedere le righe com'erano alla sua prima lettura.

```csharp
public sealed class OrderShipping(QuerySession session)
{
    // scarta senza lock gli ordini non pagati, poi blocca l'ordine e ricontrolla tutto: altre sessioni possono averlo cambiato mentre questa aspettava
    public async Task<bool> ShipAsync(long orderId)
    {
        bool isShipped = false;
        await session.RunInTransactionAsync(async ct =>
        {
            SelectQuery statusQuery = new SelectQuery()
                .Select("status")
                .From("orders")
                .Where(new PredicateCollection().AddComparison("id", orderId));
            if (await session.GetScalarAsync<string>(statusQuery, ct) != "paid") return;
            SelectQuery lockQuery = statusQuery
                .Clone()
                .ForUpdate();
            string? status = await session.GetScalarAsync<string>(lockQuery, ct);
            SelectQuery missingQuery = new SelectQuery()
                .SelectCount()
                .From("order_items")
                .Where(new PredicateCollection()
                    .AddComparison("order_id", orderId)
                    .AddComparison("is_ready", false));
            if (status != "paid" || await session.GetScalarAsync<int>(missingQuery, ct) > 0) return;
            UpdateQuery shipQuery = new UpdateQuery()
                .Update("orders")
                .Set("status", "shipped")
                .Where(new PredicateCollection().AddComparison("id", orderId));
            isShipped = await session.ExecuteAsync(shipQuery, ct) == 1;
        }, new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted });
        return isShipped;
    }
}
```

Su MySQL e MariaDB, senza il livello, l'ultimo controllo conterebbe le righe com'erano alla prima lettura, prima dell'attesa.

Un'azione con un livello si unisce alla transazione aperta solo se ha lo stesso livello. Con un livello diverso, o se la transazione è stata aperta senza, `RunInTransactionAsync` lancia una `InvalidOperationException` prima di eseguire l'azione, perché il livello di una transazione aperta non può cambiare: va chiesto dove la transazione comincia. Un'azione senza livello si unisce a qualsiasi transazione, e così le scritture di un crudder. Di una transazione aperta dal chiamante o da un'altra libreria, la sessione conosce il livello che dice il suo driver: read committed su PostgreSQL e SQL Server se è stata aperta senza, e serializable su SQLite anche se è stato chiesto read committed o repeatable read.

Il livello va al driver, che rifiuta quelli che non conosce e ne adatta alcuni:

- **SQLite**: read committed e repeatable read diventano serializable, `ReadUncommitted` legge i dati non ancora confermati solo con la cache condivisa (`Cache=Shared`), e `Snapshot` viene rifiutato.
- **PostgreSQL**: `ReadUncommitted` funziona come read committed, `Snapshot` come repeatable read.
- **MySQL e MariaDB**: `Snapshot` è un repeatable read che vede i dati com'erano all'inizio della transazione.
- **SQL Server**: `Snapshot` va abilitato sul database (`ALLOW_SNAPSHOT_ISOLATION`).

La transazione successiva non tiene mai il livello di quella prima, ma i comandi eseguiti fuori da una transazione possono tenerlo:

- **SQL Server** tiene il livello sulla connessione fino alla sua transazione successiva, anche quando la connessione torna nel pool e la prende un'altra sessione. Dopo una transazione con `ReadUncommitted`, le letture semplici di un'altra richiesta possono vedere dati non ancora confermati. `ReadCommitted` non ha effetti, perché è il default. Per gli altri livelli usa una data source con una propria stringa di connessione (ad esempio un altro `Application Name`), che ha un pool suo, ed esegui tutti i suoi comandi in una transazione.
- **MySQL e MariaDB** lo tengono solo fino alla transazione successiva o alla fine della sessione, con `ConnectionReset=true`, il default di MySqlConnector.

Su una connessione del chiamante senza una transazione la sessione ne apre una sua, con il livello chiesto. Un `IExternalTransactionManager` riceve le opzioni in `BeginAsync(options)`, e apre la transazione della sua libreria con il loro livello.

## Attesa di un lock

Di norma una transazione che trova una riga bloccata da un'altra aspetta quanto dice il server (50 secondi su MySQL e MariaDB, senza limite su PostgreSQL e SQL Server). `TransactionOptions.LockWaitTimeoutMs` imposta quanto aspetta, in millisecondi, per le transazioni che la sessione apre: passato quel tempo il database lancia il suo errore (1205 su MySQL e MariaDB, `55P03` su PostgreSQL, 1222 su SQL Server).

```csharp
// una sessione su una data source, e una transazione che rinuncia dopo 5 secondi su una riga bloccata
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using QuerySession session = new(dataSource, MySqlDialect.Instance);
await session.RunInTransactionAsync(async ct =>
{
    await session.ExecuteAsync("UPDATE orders SET status = 'shipped' WHERE id = 1", cancellationToken: ct);
}, new TransactionOptions { LockWaitTimeoutMs = 5000 });
```

- Il valore va da 1 a `Int32.MaxValue`, oppure `TransactionOptions.INFINITE_LOCK_WAIT` per aspettare senza limite. Lo zero è rifiutato, perché i database gli danno significati opposti (nessun limite su PostgreSQL, nessuna attesa su SQL Server).
- L'attesa è per ogni lock, non per l'intera transazione: una transazione che aspetta più lock può durare di più.
- MySQL e MariaDB contano in secondi interi, quindi il valore è arrotondato per eccesso (1500 diventa 2 secondi).
- L'attesa torna a quella del server quando la transazione finisce, anche se fallisce, e la connessione torna al pool senza. Su PostgreSQL finisce da sola con la transazione. Su MySQL, MariaDB e SQL Server torna al valore predefinito del server, quindi un'attesa impostata a mano su una tua connessione va persa; le azioni eseguite dopo il commit hanno ancora l'attesa della transazione.
- SQLite non ha un'attesa per i lock: con l'opzione viene lanciata `NotSupportedException` prima di aprire la transazione.
- Funziona tramite `QuerySession`, che conosce il database; una `DbSession` semplice la rifiuta.
- Vale per le transazioni che apre la sessione: sulla connessione propria, su una connessione del chiamante senza transazione, o tramite un `IExternalTransactionManager`. Un'azione con un'attesa si unisce a una transazione aperta solo se la sessione l'ha aperta con la stessa attesa; altrimenti viene lanciata `InvalidOperationException` prima di eseguire l'azione, perché l'attesa di una transazione aperta non può cambiare: chiedila dove la transazione comincia.

Due casi da conoscere, in una transazione che non è quella aperta dalla sessione: un gestore passato a `RunInTransactionAsync` che assorbe l'errore di un'azione lascia nella transazione quello che l'azione aveva già scritto, perché non viene annullato niente; e l'errore di un hook lascia la scrittura nella transazione del chiamante, che deve annullarla chi l'ha aperta.

## Prima del commit

`BeforeCommitAsync` esegue un'azione dentro la transazione, subito prima del suo commit: il lavoro che deve far parte dello stesso commit ma si può fare solo a scritture finite, come righe raccolte strada facendo e scritte insieme, o un controllo che rifiuta tutto il commit.

```csharp
public sealed class StockService(QuerySession session)
{
    // prende la merce dal magazzino: il controllo gira al commit della transazione del chiamante, quando tutta la merce è stata presa
    public async Task TakeAsync(long productId, int quantity)
    {
        UpdateQuery takeQuery = new UpdateQuery()
            .Update("stock")
            .Set("quantity", SqlExpression.Add(SqlExpression.Column("quantity"), SqlExpression.Value(-quantity)))
            .Where(new PredicateCollection().AddComparison("product_id", productId));
        await session.ExecuteAsync(takeQuery);
        await session.BeforeCommitAsync(async ct =>
        {
            SelectQuery negativeQuery = new SelectQuery()
                .SelectCount()
                .From("stock")
                .Where(new PredicateCollection().AddComparison("quantity", 0, Operator.LessThan));
            if (await session.GetScalarAsync<int>(negativeQuery, ct) > 0) throw new InvalidOperationException("The stock cannot go below zero");
        });
    }
}
```

Le azioni vengono eseguite in ordine al commit della transazione aperta dalla sessione, anche quelle aggiunte mentre girano (ad esempio dagli hook dei crudder che usano), finché non ne restano. Vedono le scritture della transazione, e quello che scrivono viene confermato con lei. Se una lancia un'eccezione, le altre non girano, nulla viene confermato e le azioni dopo il commit vengono scartate: `RunInTransactionAsync` annulla la transazione e passa l'errore al suo gestore, mentre dopo `CommitTransactionAsync` la transazione resta aperta e si può solo annullare. Un'azione non può aprire, confermare o annullare la transazione. Anche un rollback scarta le azioni, e senza transazione un'azione viene eseguita subito. In una transazione del chiamante di una connessione esterna `BeforeCommitAsync` lancia un'eccezione, perché il commit è del chiamante.

## Dopo il commit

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

## Dopo il rollback

`AfterRollbackAsync` esegue un'azione dopo l'annullamento della transazione: il lavoro che il database non può annullare, come un file già scritto su disco, o uno stato raccolto in memoria per il commit (l'hook di [una voce per ogni transazione](hooks.md#una-voce-per-ogni-transazione)).

```csharp
// IFileStore: un servizio della tua applicazione che salva i file
public sealed class AttachmentService(QuerySession session, IFileStore files)
{
    // salva il file prima della riga che lo indica, e lo cancella se la transazione viene annullata
    public async Task AddAsync(long orderId, string fileName, byte[] content)
    {
        await session.RunInTransactionAsync(async ct =>
        {
            string path = await files.SaveAsync(fileName, content, ct);
            await session.AfterRollbackAsync(token => files.DeleteAsync(path, token), ct);
            InsertQuery attachmentQuery = new InsertQuery()
                .Into("attachments")
                .Values(("order_id", orderId), ("path", path));
            await session.ExecuteAsync(attachmentQuery, ct);
        });
    }
}
```

Le azioni vengono eseguite in ordine dopo `RollbackTransactionAsync`, dopo l'annullamento di `RunInTransactionAsync` quando la sua azione lancia un'eccezione, e quando la connessione cade durante la transazione. Girano tutte anche se una fallisce: il rollback lancia i loro errori, mentre `RunInTransactionAsync` li ignora, per tenere l'errore che ha causato l'annullamento. Un commit le scarta, anche un commit che fallisce, anche quando l'ha rifiutato il database: la sessione non sa sempre se i dati sono stati confermati, e disfare il lavoro di dati confermati farebbe più danni che lasciare qualcosa in giro. Le scarta anche una sessione chiusa con la transazione ancora aperta. Un'azione dopo il rollback non può aprire una transazione, nemmeno in modo implicito: `RunInTransactionAsync`, `InsertManyAsync` e le scritture di un crudder con gli hook vengono rifiutati, e anche questo errore `RunInTransactionAsync` lo ignora. Senza transazione non c'è niente da annullare, e l'azione non viene mai eseguita.

## Decoratori

Un decoratore avvolge una sessione per aggiungere un comportamento, come un log dell'SQL o la ripetizione degli errori temporanei. Deriva da `DbSessionDecoratorBase`, che passa ogni chiamata alla sessione avvolta, e riscrive solo quello che cambia: i membri aggiunti a `IDbSession` nelle versioni successive arrivano alla sessione avvolta senza cambiarlo. `BeginTransactionAsync` e `RunInTransactionAsync` senza opzioni chiamano le versioni con `TransactionOptions`, quindi un decoratore delle transazioni riscrive solo quelle, e vede anche le transazioni dei crudder.

```csharp
// scrive nel log l'SQL eseguito come testo e quanto è durato, e lascia il resto alla sessione avvolta
public sealed class LoggingSession(IDbSession session, ILogger<LoggingSession> logger) : DbSessionDecoratorBase(session)
{
    public override async Task<int> ExecuteAsync(string sql, CommandOptions? options = null, CancellationToken cancellationToken = default)
    {
        long started = Stopwatch.GetTimestamp();
        int rows = await base.ExecuteAsync(sql, options, cancellationToken);
        logger.LogInformation("{Sql}: {Rows} rows in {Elapsed}", sql, rows, Stopwatch.GetElapsedTime(started));
        return rows;
    }
}
```

Una sessione di query lo usa come qualsiasi altra: `new QuerySession(new LoggingSession(new DbSession(dataSource), logger), MySqlDialect.Instance)`.

## Batch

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

## Comandi preparati

Di default una sessione esegue i suoi comandi come testo. `session.PrepareCommands = true` prepara ogni comando sul server prima di eseguirlo. Una query del query builder sceglie per sé con `SetPrepared(true)` o `SetPrepared(false)`, e la ridà alla sessione con `SetPrepared(null)` (si legge con `GetPrepared()`, null quando lascia la scelta alla sessione), e una chiamata con testo SQL con le sue `CommandOptions` (`session.ExecuteAsync(sql, new CommandOptions { Parameters = parameters, Prepare = true })`): la scelta vale solo per quell'esecuzione e cambia come la query viene eseguita, non il suo testo SQL. Le opzioni portano anche i parametri, e un `Dictionary<string, object?>` diventa opzioni da solo, quindi `session.ExecuteAsync(sql, parameters)` resta com'è. Il driver deduce il tipo di un parametro dal suo valore .NET; per sceglierlo, passa il valore con il suo tipo, `new DbParameterValue("a@x.it", DbType.AnsiString) { Size = 100 }`, ovunque sia accettato un valore, anche nelle condizioni del query builder. Un batch per il driver è un comando solo: sceglie con le sue `BatchOptions` (`session.GetBatchReaderAsync(queries, new BatchOptions { Prepare = true })`), e le scelte delle sue query non contano. Un crudder sceglie per tutte le query che costruisce con `crudder.SetPrepared(true)` (`GetPrepared()`, `SetPrepared(null)` per ridare la scelta alla sessione), compresi i suoi batch interni (l'insert o l'update con la rilettura della riga); una query passata a `SelectQueryAsync` tiene la sua scelta quando ne ha una, mentre un `CrudderBatch` e lo scrittore di `BulkWriteAsync` seguono la sessione.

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
