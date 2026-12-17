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

## La TableMap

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
| `SelectQueryAsync(query)` | esegue la tua `SelectQuery` e ne legge le righe come entity, trovando le colonne per nome |
| `CountAsync()`, `CountWhereAsync(condition)`, `CountDistinctAsync()`, `CountDistinctWhereAsync(condition)` | `COUNT(*)`, `COUNT(DISTINCT chiave)` |
| `InsertAsync(entity)` | `INSERT` delle colonne impostate, poi rilegge la chiave, i default e le colonne generate (con `RETURNING` dove c'è, altrimenti con `LAST_INSERT_ID()` e una select per chiave, in una transazione) |
| `InsertManyAsync(entities)` | `InsertAsync` per ogni entity, inviati in batch da 500 entity, un round trip ciascuno, quando il driver supporta i batch (altrimenti uno alla volta) |
| `BulkInsertAsync(entities)` | `INSERT` su più righe, il più veloce, senza rilettura e senza hook |
| `BulkInsertUnnestAsync(entities)` (`Zenze.Orm.PostgreSql`) | un solo `INSERT ... SELECT unnest(...)` con un array per colonna, senza il limite di 65.535 parametri; niente colonne array, senza rilettura e senza hook |
| `BulkCopyAsync(entities)` (`Zenze.Orm.PostgreSql.Npgsql`) | `COPY` binario di PostgreSQL, più veloce di `BulkInsertAsync` per migliaia di righe; non salta le righe rifiutate, senza rilettura e senza hook |
| `UpdateAsync(entity)`, `UpdateManyAsync` | `UPDATE` delle colonne modificate per chiave primaria; non esegue nulla se non è cambiato nulla |
| `InsertIgnoreAsync`, `InsertManyIgnoreAsync`, `BulkInsertIgnoreAsync` | lo stesso, saltando le righe che il database rifiuta, come lo fa il database (vedi sotto); una riga saltata non viene riletta, tiene le sue modifiche (tranne con `BulkInsertIgnoreAsync`) e non esegue hook |
| `UpdateIgnoreAsync`, `UpdateManyIgnoreAsync`, `DeleteIgnoreAsync`, `DeleteManyIgnoreAsync`, `DeleteWhereIgnoreAsync`, `DeleteAllIgnoreAsync` (`Zenze.Orm.MySql`; `Zenze.Orm.Sqlite` ha quelli di update) | lo stesso, saltando le righe che il database rifiuta con `UPDATE IGNORE` e `DELETE IGNORE` (MySQL, MariaDB) o `UPDATE OR IGNORE` (SQLite); dove il database non ha quell'istruzione (PostgreSQL, SQL Server, e `DELETE` su SQLite) lo rifiuta con `NotSupportedException` quando la query viene costruita |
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
