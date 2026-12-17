# Hook

[English](../en/hooks.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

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

- **Cosa riceve.** `change.Action` (insert, update, delete, o upsert, che non dice quale dei primi due), `change.Table`, `change.Entity` (con i valori riletti, ad esempio la chiave generata), `change.PrimaryKey` e `change.Changes`: le colonne scritte con il valore vecchio e quello nuovo. Un insert e un upsert danno le colonne scritte, un update le colonne modificate, un delete nessuna. I valori vecchi vengono dal tracciamento delle modifiche della entity, quindi sono noti solo per una entity letta dal database o già scritta.
- **Quando gira.** Dopo `InsertAsync`, `InsertManyAsync` (una volta per ogni entity), `UpsertAsync`, `UpdateAsync`, `UpdateManyAsync`, le loro varianti `Ignore`, `DeleteAsync` e `DeleteManyAsync` (una volta per ogni entity) e le loro varianti `Ignore`, solo quando è stata scritta una riga. La sessione passata all'hook è quella del crudder, quindi quello che l'hook scrive sta nella stessa transazione.
- **Lavoro fuori dal database.** Un hook gira prima del commit: quello che deve succedere solo quando la scrittura è confermata (un messaggio, una cache) va in `session.AfterCommitAsync(...)` dall'hook.
- **Quando non gira.** Le scritture senza entity: `BulkInsertAsync`, `BulkInsertIgnoreAsync`, `BulkInsertUnnestAsync`, `BulkCopyAsync`, `BulkUpsertAsync`, `DeleteWhereAsync`, `DeleteAllAsync()`, le query scritte a mano; le righe saltate da una variante o da un modificatore `Ignore`.
- **Registrazione.** Ogni `ICrudderHook` registrato nella dependency injection viene dato alla `CrudderFactory` di ogni registrazione, nell'ordine di registrazione; fuori dalla dependency injection passali a `new CrudderFactory(session, hooks: hooks)`. Un crudder riceve gli hook della sua factory quando viene creato, e non si possono cambiare dopo (`crudder.Hooks` è di sola lettura).
