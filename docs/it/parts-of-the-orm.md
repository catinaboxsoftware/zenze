# Le parti dell'Orm: Entity, TableMap e Crudder

[English](../en/parts-of-the-orm.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

Per una tabella `users` Zenze genera una entity, una mappa e un crudder, più le enumerazioni delle sue colonne ENUM, in quattro cartelle e namespace:

```
Data/Shop/
  Entities/           User.cs (tuo)          Generated/User.g.cs
  Enums/              UserEnums.g.cs
  TableMaps/          UserTableMap.g.cs
  Crudders/           UserCrudder.cs (tuo)   Generated/UserCrudder.g.cs
```

Le parti generate (`.g.cs`) vengono sovrascritte a ogni generazione; le parti scritte a mano vengono create una volta, vuote, e non vengono più toccate.

## La Entity

Una classe con una proprietà per colonna, nel namespace `Entities`. Deriva da `EntityBase<TEntity>`, che centralizza copia, clonazione, idratazione e change tracking con bitmap: `Hydrate(source)` copia i valori salvati e resetta il change tracker; `Hydrate(this)` accetta i valori correnti senza ricopiarli. La classe generata mantiene soltanto metadati delle colonne, proprietà e assegnazioni di copia tipizzate; il crudder chiama direttamente il contratto dell’entity. È **partial**: aggiungi i tuoi membri nel file scritto a mano.

`EntityBase<TEntity>` espone `CopyTo`, `Clone`, `Hydrate`, `ClearChangedColumns`, `MarkAllColumnsChanged`, `SetColumnChange`, `IsColumnChanged` e `GetOriginalValue`. `ClearChangedColumns()` accetta i valori correnti come salvati senza ricopiarli; `Hydrate(source)` copia i valori, comprese tutte le componenti della primary key, e poi lo chiama. `CopyTo(destination, includePrimaryKey: false)` conserva per default le chiavi del destinatario; `Clone(includePrimaryKey: false)` mantiene le chiavi della nuova istanza. Passa `true` per copiare anche tutte le componenti della primary key. I valori generati che non appartengono alla chiave vengono copiati in entrambi i casi. `SetColumnChange(column, true)` marca una colonna senza modificarne il valore né inventare un valore originale; `false` azzera soltanto quel flag e il relativo valore originale registrato.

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
- **Colonne generate** (`AS (...)`): hanno un setter internal; solo il crudder le imposta, con il valore letto dal database. Una `rowversion` ne ha uno pubblico, per rimettere il valore arrivato da un form.
- **Colonne ENUM**: diventano un'enumerazione in `UserEnums`, nel namespace `Enums` (ad esempio `UserEnums.Status.Active`), con la conversione da e verso il testo salvato nel database.
- **Tipi**: `tinyint(1)` è `bool`, gli interi unsigned sono tipi unsigned (PostgreSQL non li ha: dopo una migrazione una colonna `INT UNSIGNED` diventa `integer` o `bigint`, e lo scaffold del nuovo database genera `int` o `long`), `date` è `DateOnly`, `uuid` è `Guid`; un `char(36)` o `binary(16)` di MySQL o MariaDB è un `Guid` come dice `--guid-policy` (per default solo se indicato con `--guid`).

## La TableMap

La mappa della tabella, usata per scrivere le query: il nome della tabella, un alias opzionale, uno schema opzionale e una `ColumnMap<T>` tipizzata per colonna, con gli stessi nomi delle proprietà della entity. `T` è il tipo .NET della colonna (`ColumnMap<decimal>`, `ColumnMap<string?>` per una colonna che accetta NULL, `ColumnMap<UserEnums.Status>` per una colonna ENUM): le condizioni, `Set` e `Value` su di lei accettano solo valori di quel tipo, e li scrivono come li salva il database (un'enumerazione come il suo testo, un GUID come testo dove la colonna lo salva così, un cast verso un'enumerazione di PostgreSQL).


Le mappe delle colonne contengono anche il comportamento del database usato da `CrudderBase`:

| Flag | Significato |
|---|---|
| `IsPrimaryKey` | La colonna appartiene alla primary key; `TableMapBase.GetPrimaryKey()` conserva l’ordine dichiarato delle componenti. |
| `IsGenerated` | La colonna è calcolata dal database e viene omessa da INSERT e UPDATE. |
| `IsAutoIncrement` | Il database assegna un numero incrementale quando la colonna è omessa nell’insert. |
| `IsSetOnInsert` | Il database può fornire un valore all’insert: default, NULL implicito, auto-increment o valore calcolato. |
| `IsUpdatedOnUpdate` | Il database può aggiornare automaticamente il valore tramite un calcolo o `ON UPDATE`. |
| `IsConcurrencyToken` | La colonna cambia a ogni update: il crudder la usa per rifiutare la modifica di una riga cambiata da altri (vedi [Righe modificate da altri](#righe-modificate-da-altri)). |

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

## Il Crudder

La classe che legge e scrive le righe di una tabella, costruita su `CrudderBase`. Crealo dalla `CrudderFactory`, usalo, buttalo: conserva le join che aggiungi, quindi non è fatto per essere condiviso. Il suo costruttore è privato: un crudder si crea solo da una factory, che gli dà la sessione, gli hook e lo schema di default (`crudders.Create<UserCrudder>()`, oppure `crudders.Create<UserCrudder, UserTableMap>(mappa)` su una mappa creata prima).

Le foreign key generano anche `GetRelated[Tabella]By[Colonna]Async(entity)` sul crudder referente e `GetRelated[Tabella]ListBy[Colonna]Async(entity)` sul crudder referenziato. `[Tabella]` è il nome dell'entity generata; per le chiavi composite, `[Colonna]` concatena i nomi delle proprietà generate nell'ordine della foreign key. Questi metodi restituiscono un'entity o una lista, creano internamente le mappe tramite la table map factory del chiamante e usano la sua sessione e transazione e restituiscono null o una lista vuota senza eseguire query quando il valore di una foreign key diretta è NULL. Vengono generate solo le relazioni fra tabelle incluse nello scaffold; le join restano esplicite.

I metodi `List` accettano anche `where`, `orderBy` e `limit`: `where` e `orderBy` sono funzioni della table map delle righe correlate (`table => new PredicateCollection().AddComparison(table.Status, "open")`, `table => [(table.CreatedAt, SortDirection.Descending)]`), perché il codice generato legge la tabella correlata con un alias. Quando la relazione è uno-a-molti su una sola colonna che non è un'enumerazione, il crudder referenziato ha un secondo metodo con lo stesso nome che accetta `IEnumerable<TEntity>` e restituisce un `ILookup` delle entity correlate per valore della colonna, con una query per ogni blocco di valori distinti, dimensionato sui parametri che il dialetto ammette, invece di una per entity; un'entity senza righe correlate dà un gruppo vuoto. I gruppi confrontano i valori così come vengono letti: due valori che solo il database considera uguali, per le maiuscole (`citext`, una collation che le ignora) o per gli spazi finali (`char(n)`), stanno in gruppi diversi.

| Metodo | SQL |
|---|---|
| `SelectByPrimaryKeyAsync(id, lockMode, lockWait)` | `SELECT` delle colonne mappate `WHERE` chiave, `LIMIT 1`, con il lock di riga se richiesto |
| `SelectAllAsync(limit, offset, orderBy, lockMode, lockWait)`, `SelectWhereAsync(where, limit, offset, orderBy, lockMode, lockWait)` | ordinati per chiave primaria, o per le colonne di `orderBy` (`[(table.Name, SortDirection.Descending)]`) e poi per chiave primaria; paginati se vuoi; `lockMode` (`LockMode.Update` o `LockMode.Share`, con `lockWait`) aggiunge `FOR UPDATE` o `FOR SHARE` e richiede una transazione |
| `SelectFirstAsync(orderBy, lockMode, lockWait)`, `SelectFirstWhereAsync(where, orderBy, lockMode, lockWait)` | la prima riga (`LIMIT 1`), nello stesso ordine delle letture sopra, o null |
| `ExistsAsync()`, `ExistsWhereAsync(where)` | `SELECT` della chiave con `LIMIT 1`: se c'è almeno una riga, anche con condizioni |
| `SelectDistinctAllAsync`, `SelectDistinctWhereAsync` | lo stesso con `SELECT DISTINCT` |
| `SelectStreamingAllAsync(limit, offset, orderBy)`, `SelectStreamingWhereAsync(where, limit, offset, orderBy)` | le stesse letture, una entity alla volta con `await foreach` (vedi [Una riga alla volta](#una-riga-alla-volta)) |
| `SelectQueryAsync(query)` | esegue la tua `SelectQuery` e ne legge le righe come entity, trovando le colonne per nome |
| `CountAsync()`, `CountWhereAsync(condition)`, `CountDistinctAsync()`, `CountDistinctWhereAsync(condition)` | `COUNT(*)`, `COUNT(DISTINCT chiave)` |
| `InsertAsync(entity)` | `INSERT` delle colonne impostate, poi rilegge la chiave, i default e le colonne generate (con `RETURNING` dove c'è, altrimenti con `LAST_INSERT_ID()` e una select per chiave, in una transazione) |
| `InsertManyAsync(entities)` | `InsertAsync` per ogni entity, inviati in batch da 500 entity, un round trip ciascuno, quando il driver supporta i batch (altrimenti uno alla volta); quando si scrivono tutte le colonne della tabella, e quindi non si rilegge niente, le righe vanno in `INSERT` a più righe dentro il batch |
| `BulkInsertAsync(entities)` | `INSERT` su più righe, il più veloce, senza rilettura e senza hook |
| `BulkInsertUnnestAsync(entities)` (`Zenze.Orm.PostgreSql`) | un solo `INSERT ... SELECT unnest(...)` con un array per colonna, senza il limite di 65.535 parametri; niente colonne array, senza rilettura e senza hook |
| `BulkCopyAsync(entities)` (`Zenze.Orm.PostgreSql.Npgsql`) | `COPY` binario di PostgreSQL, più veloce di `BulkInsertAsync` per migliaia di righe; non salta le righe rifiutate, senza rilettura e senza hook |
| `UpsertAsync(entity, keyColumns, updateColumns)`, `BulkUpsertAsync(entities, keyColumns, updateColumns)` | inserisce, o aggiorna la riga con la stessa chiave (vedi [Upsert](#upsert)) |
| `UpdateAsync(entity)`, `UpdateManyAsync` | `UPDATE` delle colonne modificate per chiave primaria; non esegue nulla se non è cambiato nulla. Più entity si aggiornano in una transazione, una istruzione ciascuna, inviate in batch da 500 (con la rilettura delle righe che il database cambia) quando il driver supporta i batch e la tabella non ha una colonna di concorrenza né trigger |
| `InsertIgnoreAsync`, `InsertManyIgnoreAsync`, `BulkInsertIgnoreAsync` | lo stesso, saltando le righe che il database rifiuta, come lo fa il database (vedi sotto); una riga saltata non viene riletta, tiene le sue modifiche (tranne con `BulkInsertIgnoreAsync`) e non esegue hook |
| `UpdateIgnoreAsync`, `UpdateManyIgnoreAsync`, `DeleteIgnoreAsync`, `DeleteManyIgnoreAsync`, `DeleteWhereIgnoreAsync`, `DeleteAllIgnoreAsync` (`Zenze.Orm.MySql`; `Zenze.Orm.Sqlite` ha quelli di update) | lo stesso, saltando le righe che il database rifiuta con `UPDATE IGNORE` e `DELETE IGNORE` (MySQL, MariaDB) o `UPDATE OR IGNORE` (SQLite); dove il database non ha quell'istruzione (PostgreSQL, SQL Server, e `DELETE` su SQLite) lo rifiuta con `NotSupportedException` quando la query viene costruita |
| `RefreshAsync(entity)` | rilegge la riga |
| `DeleteAsync(entity)`, `DeleteManyAsync(entities)`, `DeleteWhereAsync(where)` | `DELETE` per chiave (una istruzione per entity, in una transazione per più entity, inviate in batch da 500 quando il driver supporta i batch e la tabella non ha una colonna di concorrenza né trigger), o per condizioni (mai con condizioni vuote) |
| `DeleteAllAsync()` | `DELETE` di tutte le righe, senza condizioni: il modo esplicito di svuotare la tabella (è una `DELETE`, non una `TRUNCATE`: fa scattare i trigger e non azzera gli auto-increment) |

Le varianti `Ignore` usano la forma nativa di ogni database, con il suo significato:

| Database | Insert | Update | Delete |
|---|---|---|---|
| MySQL | `INSERT IGNORE`: salta le righe in conflitto su una chiave unica o che violano una foreign key o un CHECK, e trasforma altri errori (ad esempio un valore troppo lungo) in avvisi, adattando il valore | `UPDATE IGNORE`, lo stesso; la riga viene riletta | `DELETE IGNORE`: salta le righe che violano una foreign key, che non vengono contate |
| MariaDB | `INSERT IGNORE`, come MySQL | rifiutato: MariaDB non dice quali righe salta `UPDATE IGNORE` | `DELETE IGNORE`, come MySQL |
| PostgreSQL | `ON CONFLICT DO NOTHING`: salta solo i conflitti di chiave unica e dei vincoli di esclusione | nessuno: PostgreSQL non ha un `UPDATE` del genere | nessuno: PostgreSQL non ha una `DELETE` del genere |
| SQLite | `INSERT OR IGNORE`: salta le violazioni di UNIQUE, PRIMARY KEY, NOT NULL e CHECK, non quelle delle foreign key | `UPDATE OR IGNORE`, lo stesso | nessuno: SQLite non ha una `DELETE` del genere |
| SQL Server | rifiutato: usa una `InsertQuery` con `OnConflictIgnore` e le colonne della chiave | nessuno | nessuno |

Update e delete saltano le righe rifiutate solo dove il database ha un modo per farlo, quindi le loro forme Ignore arrivano con i pacchetti dei provider: `await users.UpdateIgnoreAsync(user)` con `Zenze.Orm.MySql` o `Zenze.Orm.Sqlite`, oppure `Ignore()` su una `UpdateQuery` o una `DeleteQuery` con `Zenze.Providers.MySql` o `Zenze.Providers.Sqlite` (sulle query del core, `AddModifier(IgnoreModifier.Instance)` è lo stesso, e `Insert` ha già `Ignore()`). Il dialetto scrive il modificatore e lo rifiuta dove il database non ce l'ha, come mostra la tabella. MariaDB non dice quali righe salta `UPDATE IGNORE`, quindi il crudder lo rifiuta con `NotSupportedException` (una `UpdateQuery` con `Ignore()` gira comunque). L'insert è disponibile ovunque tranne che su SQL Server, quindi le sue forme Ignore sono sul crudder stesso. Ogni scrittura ha il tag del metodo chiamato, per esempio `/* UserCrudder.UpdateIgnoreAsync */`.

Per saltare solo i conflitti di chiave unica su ogni database, scrivi l'insert con `OnConflictIgnore()` (su SQL Server con le colonne della chiave). `BulkInsertIgnoreAsync` non rilegge le righe, quindi non sa quali ha saltato: azzera le modifiche di ogni entity, come `BulkInsertAsync`.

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

**Hook.** I crudder eseguono gli hook registrati dopo ogni scrittura di una entity: vedi [Hook](hooks.md#hook).

## Una riga alla volta

Per un'esportazione o un report con molte righe, `SelectStreamingAllAsync` e `SelectStreamingWhereAsync` leggono una entity alla volta con `await foreach`, senza tenerle tutte in memoria:

```csharp
// scrive su un file ogni ordine pagato, tenendone in memoria uno alla volta
public sealed class OrderExport(CrudderFactory crudders)
{
    public async Task WriteAsync(TextWriter writer, CancellationToken cancellationToken)
    {
        OrderCrudder orders = crudders.Create<OrderCrudder>();
        await foreach (Order order in orders.SelectStreamingWhereAsync(orders.Table.Status.EqualTo("paid"), cancellationToken: cancellationToken))
        {
            await writer.WriteLineAsync($"{order.Id};{order.Total}");
        }
    }

    // per modificare le righe leggile invece a blocchi: tra uno e l'altro la connessione è libera
    public async Task ArchiveAsync(CancellationToken cancellationToken)
    {
        OrderCrudder orders = crudders.Create<OrderCrudder>();
        int lastId = 0;
        while (true)
        {
            List<Order> block = await orders.SelectWhereAsync(orders.Table.Id.GreaterThan(lastId), limit: 1000, cancellationToken: cancellationToken);
            if (block.Count == 0)
            {
                return;
            }
            foreach (Order order in block)
            {
                order.Status = "archived";
            }
            await orders.UpdateManyAsync(block, cancellationToken);
            lastId = block[^1].Id;
        }
    }
}
```

- La query parte quando comincia il ciclo, e riparte a ogni ciclo sullo stesso risultato. Un filtro LINQ sul risultato scarta righe che il database ha già mandato: metti le condizioni nel metodo.
- **Finché il ciclo non finisce la sessione non esegue altro**: un altro comando, un commit o un rollback lancia una `InvalidOperationException` su ogni database (con una tua classe di sessione, l'errore del driver). Usa un'altra sessione dentro il ciclo, o i blocchi dell'esempio.
- Uscire prima dal ciclo annulla la query. In una transazione no, perché PostgreSQL renderebbe la transazione inutilizzabile: il driver legge le righe rimaste, quindi chiedi solo quelle che ti servono con `limit`.
- Sotto qualche decina di migliaia di righe la lista è più semplice e libera subito la connessione.
- Per le tue classi e il tuo SQL, la sessione ha `GetRowsStreamingAsync` (vedi [Righe in oggetti](parts-of-zenze.md#righe-in-oggetti)).

## Upsert

`UpsertAsync` inserisce una entity oppure, quando esiste già una riga con la stessa chiave, la aggiorna, in una sola istruzione:

```csharp
// salva un utente cercato per email, che ha un indice univoco: uno nuovo viene inserito, uno esistente aggiornato
public sealed class UserImport(CrudderFactory crudders)
{
    public async Task<User> SaveAsync(string email, string name)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        User user = new() { Email = email, Name = name };
        await users.UpsertAsync(user, [users.Table.Email]);
        return user;   // con la chiave e i valori della riga nel database
    }

    // aggiorna solo il nome degli utenti che esistono già
    public Task<int> SaveAllAsync(IEnumerable<User> imported)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        return users.BulkUpsertAsync(imported, [users.Table.Email], [users.Table.Name]);
    }
}
```

- Senza colonne della chiave usa la chiave primaria; quando deve ancora generarla il database (una chiave auto-increment a 0, o una chiave con un default non impostata sulla entity) è un inserimento. Su MySQL la chiave che viene da un default non viene riletta, come con `InsertAsync`. Le colonne della chiave devono avere una chiave primaria o un indice univoco. MySQL e MariaDB non le usano per trovare la riga: aggiornano quella in conflitto su una qualsiasi chiave univoca. Quando è un'altra riga, MariaDB la rilegge sulla entity, mentre su MySQL la entity tiene i suoi valori.
- Vengono scritte le colonne impostate sulla entity, come con un insert. Una entity letta dal database non ne ha: chiama prima `MarkAllColumnsChanged()`.
- Imposta tutte le colonne di una chiave composta, anche quelle con un default: se ne manca una è un inserimento.
- Con altre colonne come chiave, la chiave auto-increment è lasciata al database, e una riga esistente tiene la sua.
- La riga viene riletta e gli hook girano con `CrudderAction.Upsert`, perché non tutti i database dicono se hanno inserito o aggiornato. `BulkUpsertAsync` non fa né l'uno né l'altro, e scrive molte righe per istruzione; non dargli due volte la stessa chiave: PostgreSQL e SQL Server la rifiutano nella stessa istruzione. Quando la chiave l'ha generata il database, rileggi le righe prima di un altro upsert delle stesse entity, che non la conoscono.
- Una chiave identity di SQL Server, e una `GENERATED ALWAYS AS IDENTITY` di PostgreSQL, non si possono scrivere, quindi usa le colonne di un'altra chiave univoca.

## Righe modificate da altri

Due persone aprono lo stesso ordine ed entrambe lo salvano: senza un controllo, la seconda sovrascrive la prima senza saperlo. Lo impedisce una **colonna di concorrenza**, che cambia a ogni update. La scegli quando generi il codice:

```bash
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --concurrency-column version
```

`UpdateAsync` e `DeleteAsync` cercano allora la riga con la sua chiave **e** il valore di quella colonna sulla entity. Se non la trovano, perché nel frattempo è stata modificata o cancellata, non scrivono nulla e lanciano una `ConcurrencyException`:

```csharp
// aggiorna un ordine, a meno che qualcun altro l'abbia modificato dopo la lettura
public sealed class OrderEditor(CrudderFactory crudders)
{
    public async Task<bool> SetStatusAsync(Order order, string status)
    {
        OrderCrudder orders = crudders.Create<OrderCrudder>();
        order.Status = status;
        try
        {
            await orders.UpdateAsync(order);
            return true;
        }
        catch (ConcurrencyException)
        {
            await orders.RefreshAsync(order);   // l'ordine com'è adesso, da mostrare di nuovo
            return false;
        }
    }
}
```

| Colonna | Chi la cambia |
|---|---|
| un intero che non accetta NULL (`version INT NOT NULL DEFAULT 1`) | il crudder, che aggiunge 1 a ogni update |
| `rowversion` su SQL Server | il database; usata senza chiederlo |
| `ON UPDATE CURRENT_TIMESTAMP(6)` su MySQL e MariaDB | il database; senza il `(6)` due modifiche nello stesso secondo sembrano uguali |

- **Form web.** Manda il valore con il form e impostalo sulla entity prima dell'update (`order.Version = form.Version`): è il valore con cui viene cercata la riga, come la chiave.
- `UpdateManyAsync` e `DeleteManyAsync` annullano tutto alla prima riga modificata da altri; l'eccezione la riporta in `Entity`, e le altre entity tornano com'erano, quindi puoi ripetere la chiamata dopo `RefreshAsync` su quella. Quando annulli una tua transazione, rileggi le sue entity.
- Il controllo conta le righe aggiornate: non usare `SET NOCOUNT ON` su SQL Server, né `UseAffectedRows=true` con MySqlConnector.
- Lo controllano solo questi metodi. Le query scritte a mano, `DeleteWhereAsync` e i caricamenti massivi no, e una query deve aggiungere da sé 1 alla versione. `UpsertAsync` rifiuta una tabella la cui versione è incrementata dal crudder. Le varianti `Ignore` la controllano ma restituiscono 0 invece di lanciare l'eccezione.

## Viste

Lo scaffold lascia fuori le viste, a meno che tu le chieda con `--view`, per nome o con `*` per tutte. Una vista riceve una classe per le sue righe, una mappa e un **reader**, che ha le letture di un crudder e nessuna scrittura:

```bash
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --singularize --view active_users
```

```csharp
// legge una pagina degli utenti attivi di un paese dalla vista active_users
public sealed class ActiveUserList(CrudderFactory crudders)
{
    public Task<List<ActiveUser>> GetAsync(string country)
    {
        ActiveUserReader users = crudders.Create<ActiveUserReader>();
        return users.SelectWhereAsync(
            users.Table.Country.EqualTo(country),
            limit: 50,
            orderBy: [(users.Table.Name, SortDirection.Ascending)]);
    }
}
```

- Il reader sta nel namespace `Readers`, e lo crea la stessa factory. Ha i metodi `Select`, `SelectStreaming`, `Exists` e `Count`, le join e i batch.
- Una vista non ha una chiave primaria, quindi le righe hanno un ordine solo se lo indichi con `orderBy`: senza, le pagine non sono stabili e SQL Server rifiuta `offset`. `CountDistinctAsync` e i metodi `SelectDistinct` confrontano tutte le colonne, cosa che PostgreSQL rifiuta con quelle `json` e SQL Server con quelle `xml`.
- PostgreSQL e SQLite non dicono quali colonne di una vista non sono mai NULL, quindi lì ogni proprietà accetta null. Su SQLite una colonna calcolata ha bisogno di un tipo: scrivila con `CAST`. Gli interi di una vista di SQLite sono `long`, anche quando la tabella ha un `INT`.
- Le viste materializzate di PostgreSQL sono comprese. Per togliere alcune viste da `*` usa `--exclude-table`. Si possono generare solo le viste dello schema della connessione.

## Oggetti in una colonna JSON

Una colonna con testo JSON è una `string`. Con `--json-column` è un oggetto di un tuo tipo, scritto con il suo namespace:

```bash
zenze scaffold --provider mysql --output Data/Shop --namespace Shop.Data --singularize --json-column users.address=Shop.Models.Address
```

```csharp
// cambia la città dell'indirizzo, che è una colonna JSON di users
public sealed class AddressBook(CrudderFactory crudders)
{
    public async Task MoveAsync(int userId, string city)
    {
        UserCrudder users = crudders.Create<UserCrudder>();
        User? user = await users.SelectByPrimaryKeyAsync(userId);
        if (user?.Address == null)
        {
            return;
        }
        user.Address.City = city;
        user.Address = user.Address;   // una modifica dentro l'oggetto non viene vista: assegnalo di nuovo
        await users.UpdateAsync(user);
    }
}
```

- Si può leggere così ogni colonna che contiene testo, anche `json`, `jsonb` e `nvarchar(max)`, ma non una di una chiave. Funzionano i tipi generici: `--json-column "users.tags=System.Collections.Generic.List<string>"`.
- La proprietà accetta sempre null, anche su una colonna `NOT NULL`, dove è il database a rifiutarlo.
- I nomi vengono scritti in camelCase e letti senza distinguere le maiuscole. Si cambia per tutta l'applicazione con `JsonColumn.Options`, una volta all'avvio; con Native AOT dagli il contesto generato per i tuoi tipi.
- Non confrontare la colonna con un oggetto: PostgreSQL lo rifiuta su `json`, e MySQL non trova nulla. Per guardare dentro il JSON scrivi la funzione del tuo database con `SqlExpression.Func` o testo SQL.
