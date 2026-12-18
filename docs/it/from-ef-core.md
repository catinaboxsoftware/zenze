# Da EF Core a Zenze

[English](../en/from-ef-core.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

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
| `Database.BeginTransactionAsync` | `RunInTransactionAsync`, oppure `BeginTransactionAsync` / `CommitTransactionAsync` sulla sessione; i primi due accettano `TransactionOptions` con il livello di isolamento |
| `FromSql`, `Database.SqlQuery`, `Database.ExecuteSql` | `GetRowsAsync(sql, read, parameters)`, `GetScalarAsync`, `ExecuteAsync(sql, parameters)` |
| concurrency token (`[ConcurrencyCheck]`, row version) | `--concurrency-column` alla generazione, e `rowversion` senza chiederlo: vedi [Righe modificate da altri](parts-of-the-orm.md#righe-modificate-da-altri) |
| `dotnet ef dbcontext scaffold` | `zenze scaffold` |
| provider in memoria per i test | test su un database vero (ad esempio Testcontainers) |

Le migrazioni non vengono generate dal modello: scrivi la modifica come script SQL, applicala con [Zenze.Migrations](migrations.md#migrazioni) (o con lo strumento che usi), e riesegui `zenze scaffold`.
