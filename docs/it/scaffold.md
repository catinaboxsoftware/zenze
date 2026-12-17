# Approfondimento: il comando scaffold

[English](../en/scaffold.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

```
zenze scaffold --provider <name> --output <directory> --namespace <namespace> [options]
```

| Opzione | Significato |
|---|---|
| `--output <directory>` | La directory del codice generato. Una directory per insieme di modelli generati (schema radice e dipendenze referenziate): i file delle tabelle che non esistono più vengono cancellati dalle sue cartelle generate (`Entities/Generated`, `Enums`, `TableMaps`, `Crudders/Generated`, `Readers/Generated`; con `--mode query` solo `Enums` e `TableMaps`). |
| `--namespace <namespace>` | Il namespace radice: il codice va nei suoi namespace `Entities`, `TableMaps`, `Crudders`, `Readers` ed `Enums`. |
| `--mode <mode>` | Cosa viene generato: `orm` (default) le entity, le table map, i crudder e le enumerazioni, per `Zenze.Orm`; `query` solo le table map e le enumerazioni, per il query builder di `Zenze.Queries` (vedi [Solo il query builder](#solo-il-query-builder)). |
| `--connection <string>` | La stringa di connessione; per default la variabile d'ambiente `ZENZE_CONNECTION`. Il database letto è quello della connessione (per PostgreSQL, lo schema corrente: il primo del `search_path`; per SQL Server, lo schema di default dell'utente, di solito `dbo`; per SQLite, il database `main` del file, ad esempio `Data Source=app.db`). |
| `--provider <name>` | Obbligatoria: `mysql`, `mariadb`, `postgresql`, `sqlite` o `sqlserver`. |
| `--singularize` | Nomi delle entity al singolare inglese: `users` dà `User`, `order_items` dà `OrderItem`. Per default una entity ha il nome della sua tabella, in PascalCase (`Users`). |
| `--entity-suffix <suffix>` | Il suffisso dei nomi delle entity, `Entity` per default, aggiunto come dice `--entity-suffix-policy`. |
| `--entity-suffix-policy <policy>` | `auto` (default): il suffisso solo sui nomi in conflitto con un tipo .NET usato dal codice generato o con una parte del namespace (`Task` dà `TaskEntity`); `all`: su ogni nome calcolato da una tabella (`users` dà `UsersEntity`). I nomi scelti con `--entity-name` restano come sono. |
| `--entity-name <[schema.]table=Name>` | Il nome della entity di una tabella, scelto a mano; ripetibile (ad esempio `--entity-name utenti=Utente` per tabelle con nomi in un'altra lingua). |
| `--exclude-table <table>` | Una tabella esclusa dal codice generato, ad esempio quella di uno strumento di migrazione; ripetibile. Un nome che non è una tabella del database viene rifiutato. |
| `--exclude-column <[schema.]tabella.colonna>` | Una colonna esclusa dal codice generato, ad esempio di un tipo che non ne ha uno .NET (`geography` su SQL Server, `point` su PostgreSQL e MySQL); ripetibile. Il crudder non la legge e non la scrive mai: usala con testo SQL. Una tabella di un altro schema, letta perché serve a una relazione, si scrive con il suo schema (`geo.places.area`). Deve accettare NULL o avere un default, a meno che si generino solo le mappe con `--mode query`, e non può far parte di una chiave. |
| `--view <nome>` | Una vista da generare, in sola lettura, o `*` per tutte (vedi [Viste](parts-of-the-orm.md#viste)); ripetibile. Un nome che non è una vista viene rifiutato. |
| `--json-column <[schema.]tabella.colonna=Tipo>` | Una colonna con testo JSON letta e scritta come un oggetto di un tuo tipo, con il suo namespace (vedi [Oggetti in una colonna JSON](parts-of-the-orm.md#oggetti-in-una-colonna-json)); ripetibile. |
| `--concurrency-column <[[schema.]tabella.]colonna>` | Una colonna che cambia a ogni update, con cui il crudder rifiuta di modificare una riga cambiata da altri dopo la lettura (vedi [Righe modificate da altri](parts-of-the-orm.md#righe-modificate-da-altri)). Il nome da solo vale per ogni tabella che la ha; ripetibile. |
| `--check` | Non scrive nulla, ed esce con 1 quando il codice non corrisponde al database. |
| `--guid-policy <policy>` | Quali colonne di MySQL, MariaDB e SQLite sono `Guid`: `manual` (default) le colonne `uuid` e quelle indicate con `--guid`; `auto` ogni colonna `uuid`, `char(36)` e `binary(16)`; `never` nessuna (`uuid` e `char(36)` sono `string`, `binary(16)` è `byte[]`). Su PostgreSQL `uuid` è sempre `Guid`, perché Npgsql non lo legge né lo confronta come testo, quindi `never` viene rifiutato; su SQL Server `uniqueidentifier` è sempre `Guid`, con la stessa regola. Su SQLite i tipi dichiarati `UUID`, `GUID` e `UNIQUEIDENTIFIER` valgono come `uuid`, mentre `binary(16)` e `BLOB(16)` restano `byte[]`, perché Microsoft.Data.Sqlite scrive i GUID come testo. Il codice generato scrive come testo i GUID `char(36)` e `uuid` e li legge in entrambe le forme, quindi funzionano con qualsiasi `GuidFormat` di MySqlConnector; `binary(16)` come `Guid` richiede il `GuidFormat` che corrisponde ai byte salvati (ad esempio `GuidFormat=Binary16`), e con un formato del genere ogni colonna `binary(16)` va letta come `Guid`. Una colonna `char(36)` con testo diverso da un GUID richiede `GuidFormat=None`, perché per default MySqlConnector legge ogni `char(36)` come un GUID. |
| `--guid <[schema.]table.column>` | Una colonna `char(36)` o `binary(16)` letta come `Guid`, con `--guid-policy manual`; ripetibile. |
| `--custom-relations <file>` | Aggiunge i percorsi ordinati di un file JSON (vedi [Relazioni custom](#relazioni-custom)). |
| `--schema-alias <fisico=generato>` | Sostituisce un nome esatto di schema nei metadati generati; ripetibile (vedi [Alias degli schemi](#alias-degli-schemi)). |
| `--help` | Mostra l'uso. |

Il codice di uscita è 0 in caso di successo, 1 per errori di database, di schema o sui file, o quando `--check` trova codice che non corrisponde, 2 per argomenti sbagliati.

**In una CI.** Applica le migrazioni a un database vuoto, poi esegui lo stesso comando con `--check`: fallisce quando qualcuno ha cambiato lo schema senza rigenerare il codice, ed elenca i file. Ignora i tuoi file partial e i fine riga. Una nuova versione dello strumento può generare codice diverso: rieseguilo dopo un aggiornamento.

**Cosa viene generato.** Le tabelle di base, e le viste chieste con `--view`; le colonne, con i commenti come documentazione; le chiavi primarie; le chiavi auto-increment e identity, e il rowid di SQLite (rilette dopo l'insert); le colonne generate (in sola lettura, rilette dopo le scritture); le colonne con `ON UPDATE` (rilette dopo gli update); le colonne ENUM e i tipi enumerazione di PostgreSQL (un'enumerazione con le conversioni; su PostgreSQL i valori vengono convertiti con un cast, perché non converte un parametro di testo). Su PostgreSQL vengono convertiti con un cast anche i valori delle colonne `citext` e `char(n)`: confrontata con un parametro di testo, `citext` non ignorerebbe le maiuscole e nessuna delle due userebbe il suo indice. Una condizione su una colonna scritta per nome (`AddComparison("u.email", ...)`) non ne conosce il tipo, quindi richiede il cast a mano: `SqlExpression.Cast(SqlExpression.Value("a@x.it"), "citext")`, con `"bpchar"` per `char(n)`. Su SQL Server le colonne `varchar` e `datetime` sono segnate nella mappa, così i loro parametri hanno il tipo della colonna, e lo sono anche le tabelle con trigger (vedi [Database e dialetti](databases-and-dialects.md)). Le foreign key generano i metodi per leggere la riga referenziata e le righe referenzianti quando entrambe le tabelle sono incluse nello scaffold.

**Chiavi primarie.** Ogni tabella ha bisogno di una chiave primaria: il crudder legge e scrive le righe per chiave, e lo scaffold rifiuta uno schema con tabelle che ne sono prive, nominandole tutte. Aggiungi la chiave, oppure escludi la tabella con `--exclude-table` (ad esempio un log o la tabella di uno strumento).

**Nomi.** I nomi di tabelle e colonne diventano PascalCase (`created_at` e `createdAt` danno `CreatedAt`, `CREATED_AT` dà `CreatedAt`). Un nome che non compilerebbe riceve un suffisso: una entity con il nome di un tipo .NET usato dal codice generato (`Task`, `Type`, `File`...) o di una parte del namespace riceve il suffisso delle entity (`Entity` per default); una colonna con il nome di un membro delle classi generate riceve `Column`. Due tabelle che danno lo stesso nome di classe vengono rifiutate: scegli un nome con `--entity-name`.

**Per un assistente AI.** `zenze guide` stampa una guida, in inglese, per scrivere codice con la versione installata di Zenze: salvala nel progetto (ad esempio `zenze guide > docs/zenze.md`) e di' all'assistente di leggerla. L'ultima versione è [llms.txt](../../llms.txt).

**Rieseguilo** ogni volta che lo schema cambia: i file generati seguono lo schema, i tuoi file partial restano come sono. I modelli interni senza alias esplicito restano indipendenti dal nome del database sorgente; i modelli cross-schema e gli alias espliciti conservano un riferimento allo schema generato risolvibile a runtime (vedi [Più database, schemi e tenant](schemas-and-tenants.md#più-database-schemi-e-tenant)).

## Relazioni custom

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

## Alias degli schemi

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

## Solo il query builder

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
