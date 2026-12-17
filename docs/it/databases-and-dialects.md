# Database e dialetti

[English](../en/databases-and-dialects.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

Ogni database ha due pacchetti: uno con il dialetto, che non dipende da nessun driver, e uno con il nome del driver, che aggiunge il driver e la registrazione e porta con sé il primo:

| Pacchetto del dialetto | Dialetto | Pacchetto del driver | Driver | Registrazione |
|---|---|---|---|---|
| `Zenze.Providers.MySql` | `MySqlDialect` | `Zenze.Providers.MySql.MySqlConnector` | MySqlConnector | `AddZenzeMySql`, `AddKeyedZenzeMySql` |
| `Zenze.Providers.MariaDb` | `MariaDbDialect` | `Zenze.Providers.MariaDb.MySqlConnector` | MySqlConnector | `AddZenzeMariaDb`, `AddKeyedZenzeMariaDb` |
| `Zenze.Providers.PostgreSql` | `PostgreSqlDialect` | `Zenze.Providers.PostgreSql.Npgsql` | Npgsql | `AddZenzePostgreSql`, `AddKeyedZenzePostgreSql` |
| `Zenze.Providers.Sqlite` | `SqliteDialect` | `Zenze.Providers.Sqlite.MicrosoftDataSqlite` | Microsoft.Data.Sqlite | `AddZenzeSqlite`, `AddKeyedZenzeSqlite` |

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

## Un altro driver

Solo i pacchetti con il nome di un driver dipendono da quel driver. Per usare un altro driver ADO.NET, o un tuo wrapper, aggiungi il pacchetto del dialetto e registra la data source con `AddZenze` (`AddKeyedZenze` per più database):

```csharp
// Program.cs: Zenze sulla data source di un altro driver (MyDriverFactory è la sua DbProviderFactory)
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
DatabaseTarget target = new("Server=localhost;Database=shop;User ID=app;Password=...", null);
builder.Services.AddZenze(
    MySqlDialect.Instance,
    (provider, connectionString) => MyDriverFactory.Instance.CreateDataSource(connectionString),
    provider => target);
builder.AddZenzeOrm();
```

Fuori dalla dependency injection, `new QuerySession(dataSource, MySqlDialect.Instance)` accetta qualsiasi `DbDataSource`.
