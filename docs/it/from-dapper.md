# Da Dapper a Zenze

[English](../en/from-dapper.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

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
