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
| `Zenze.Providers.SqlServer` | `SqlServerDialect` | `Zenze.Providers.SqlServer.MicrosoftDataSqlClient` | Microsoft.Data.SqlClient | `AddZenzeSqlServer`, `AddKeyedZenzeSqlServer` |

Il dialetto scrive la stessa query nella sintassi del suo database: virgolette, paginazione, funzioni, upsert, lock. Cosa cambia tra loro:

| | MySQL | MariaDB | PostgreSQL | SQLite | SQL Server |
|---|---|---|---|---|---|
| Identificatori | `` `name` `` | `` `name` `` | `"name"` | `"name"` | `[name]` |
| Paginazione | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` | `LIMIT n OFFSET m` (`LIMIT -1` per un offset da solo) | `TOP (n)`, oppure `OFFSET m ROWS FETCH NEXT n ROWS ONLY` (richiede un ORDER BY) |
| RETURNING | no (i crudder usano `LAST_INSERT_ID()`) | sugli INSERT | sugli INSERT | sugli INSERT | sugli INSERT, come `OUTPUT` |
| Upsert | `AS new ON DUPLICATE KEY UPDATE` | `ON DUPLICATE KEY UPDATE ... VALUES()` | `ON CONFLICT ... EXCLUDED` | `ON CONFLICT ... EXCLUDED` | `MERGE ... WITH (HOLDLOCK)`, richiede le colonne della chiave |
| FULL JOIN | no | no | sì | sì | sì |
| Lock delle righe (`FOR UPDATE`, `FOR SHARE`) | sì | sì | sì | no: una transazione che scrive blocca tutto il database | sì, come hint su ogni tabella (`UPDLOCK`, `REPEATABLEREAD`) |
| ROLLUP, CUBE, GROUPING SETS, GROUPING() | ROLLUP e GROUPING() | solo ROLLUP | sì | no | sì |
| Index e optimizer hint | sì | sì (MariaDB prima della 12 ignora gli optimizer hint come commenti) | no | no | hint di tabella (`TableHint`) |

**Schema e database.** Su MySQL e MariaDB uno schema è un database, e le tabelle di più database dello stesso server si possono usare in una query. Su PostgreSQL un database contiene gli schemi: le tabelle di più schemi si possono usare in una query, più database richiedono più connessioni. Su SQL Server un database contiene gli schemi, come su PostgreSQL. Su SQLite un database è un file: quelli collegati si possono usare in una query sulla connessione che li ha collegati.

**SQLite.** SQLite salva ogni valore con il tipo del valore, non della colonna, e conserva il tipo dichiarato sulla colonna così come è stato scritto. Lo scaffold legge i tipi dichiarati come farebbe MySQL (`INT` è `int`, `INTEGER` e `BIGINT` sono `long`, `BOOLEAN` e `TINYINT(1)` sono `bool`, `DECIMAL` è `decimal`, `DATE`, `DATETIME` e `TIME` sono date e orari) e gli altri nomi con le regole di affinità di SQLite; una sola colonna `INTEGER PRIMARY KEY` è il rowid, riletto dopo l'insert. Microsoft.Data.Sqlite scrive date, orari e GUID (in maiuscolo) come testo, quindi una colonna `UUID` o `CHAR(36)` può essere un `Guid`, una colonna `BLOB(16)` è sempre `byte[]`; il dialetto SQLite passa i decimali delle query che scrive come `double` (i parametri dell'SQL scritto a mano arrivano al driver così come sono), perché il driver li scriverebbe come testo, che SQLite non confronta come numeri con le espressioni e gli aggregati. Una colonna `DECIMAL` salva i numeri con la precisione di un `double`, non i decimali esatti di MySQL e PostgreSQL. SQLite è adatto alle applicazioni che tengono i dati in un file e allo sviluppo locale senza un server. Il codice generato da uno schema MySQL o PostgreSQL funziona anche su un file SQLite con le stesse tabelle, ma i tipi, `LIKE` (che non distingue maiuscole e minuscole per le lettere ASCII), le collation e i lock si comportano in modo diverso: i test su SQLite non sostituiscono i test sul database vero.

**SQL Server.** SQL Server 2019 e successivi. Cosa sapere prima di usarlo:

- **Parametri.** Il driver deduce il tipo di un parametro dal suo valore .NET, che per SQL Server spesso è quello sbagliato. Lo dà il dialetto: i testi hanno una dimensione fissa, così la loro lunghezza non crea un piano ciascuna, le date sono `datetime2`, e le mappe generate confrontano le colonne `varchar` e `datetime` con il loro tipo, così il confronto usa il loro indice (una colonna `varchar` con una collation di caratteri diversi da quella del database tiene un parametro Unicode, che non ne perde). Una condizione su una colonna scritta per nome non ne conosce il tipo: per una colonna `varchar` passa `new DbParameterValue("a@x.it", DbType.AnsiString) { Size = 8000 }`.
- **Trigger.** Lo scaffold segna le tabelle con trigger (`hasTriggers: true` nella mappa). Su quelle il crudder rilegge la riga dopo che i trigger sono stati eseguiti, e conta solo le righe della propria istruzione, non quelle scritte dai trigger. Se aggiungi il primo trigger a una tabella, genera di nuovo il codice: fino ad allora SQL Server rifiuta un insert che rilegge la riga (errore 334), e i conteggi comprendono le righe scritte dal trigger. Viene segnata anche una tabella le cui foreign key ne cambiano un'altra in cascata, quando quella ha dei trigger. La rilettura non supporta i trigger INSTEAD OF.
- **Upsert.** `OnConflictUpdate` e `OnConflictIgnore` richiedono le colonne della chiave, e la stessa chiave due volte in un'istruzione è un errore. `Ignore()` e gli insert `Ignore` del crudder vengono rifiutati: SQL Server non ha un INSERT del genere.
- **Lock delle righe.** `ForUpdate` tiene fuori gli altri `ForUpdate` e le scritture, ma un `ForShare` passa lo stesso, e poi fa aspettare la scrittura: una transazione che scriverà la riga deve leggerla con `ForUpdate`.
- **Chiavi identity.** SQL Server rifiuta un valore scelto per una colonna identity: lo scrive `await users.InsertIdentityAsync(user)` di `Zenze.Orm.SqlServer`.
- **Molte righe.** `await users.BulkCopyAsync(list)` di `Zenze.Orm.SqlServer.MicrosoftDataSqlClient` le carica con `SqlBulkCopy`, controllando i vincoli ed eseguendo i trigger.
- **Solo qui.** `SqlServerExpressions.StringAgg("u.name", ", ").OrderBy("u.name")` e gli hint di tabella `TableHint.Index("ix_users")`, `ForceSeek()` e `NoLock()`, aggiunti con `AddTableHint`.
- **Medie e sottoquery.** `Avg` di una colonna intera dà un intero: converti prima la colonna (`SqlExpression.Cast("o.qty", SqlDataType.Decimal)`). Una sottoquery non può avere un suo WITH: aggiungi la common table expression alla query esterna.
- **Tipi.** Le colonne `geography`, `geometry`, `hierarchyid` e `sql_variant` non hanno un tipo .NET in Zenze: escludile con `--exclude-column`, oppure escludi la loro tabella con `--exclude-table` (vedi [il comando scaffold](scaffold.md)).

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
