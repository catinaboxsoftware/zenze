# Hook

[English](../en/hooks.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

Un hook è codice che gira dopo ogni scrittura che un crudder fa sulla riga di una entity, nella stessa transazione: se lancia un'eccezione, la scrittura viene annullata (dentro una transazione del chiamante, quando l'errore arriva a chi l'ha aperta). È il posto giusto per un log delle attività, una outbox o un controllo che ha bisogno del database.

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
            .Values(("table_name", change.Table.GetName()), ("action", change.Action.ToString()), ("row_key", string.Join(",", change.PrimaryKey)), ("changes", columns));
        await session.ExecuteAsync(logQuery, cancellationToken);
    }
}
```

- **Cosa riceve.** `change.Action` (insert, update, delete, o upsert, che non dice quale dei primi due), `change.Table`, `change.Entity` (con i valori riletti, ad esempio la chiave generata), `change.PrimaryKey` e `change.Changes`: le colonne scritte con il valore vecchio e quello nuovo. Un insert e un upsert danno le colonne scritte, un update le colonne modificate, un delete nessuna. I valori vecchi vengono dal tracciamento delle modifiche della entity, quindi sono noti solo per una entity letta dal database o già scritta.
- **Quando gira.** Dopo `InsertAsync`, `InsertManyAsync` (una volta per ogni entity), `UpsertAsync`, `UpdateAsync`, `UpdateManyAsync`, le loro varianti `Ignore`, `DeleteAsync` e `DeleteManyAsync` (una volta per ogni entity) e le loro varianti `Ignore`, solo quando è stata scritta una riga. La sessione passata all'hook è quella del crudder, quindi quello che l'hook scrive sta nella stessa transazione. Quando `InsertManyAsync`, `UpdateManyAsync` o `DeleteManyAsync` inviano le istruzioni in batch, gli hook di un batch girano dopo, nell'ordine delle entity: un hook vede quindi le righe di tutto il batch già scritte, e quello che cambia su un'entity dello stesso batch non viene scritto da quella chiamata. `InsertManyAsync` legge i valori di tutte le sue entity prima del primo batch, quindi non scrive quello che un hook cambia su una qualsiasi di loro, anche nei batch successivi.
- **Lavoro fuori dal database.** Un hook gira prima del commit: quello che deve succedere solo quando la scrittura è confermata (un messaggio, una cache) va in `session.AfterCommitAsync(...)` dall'hook; quello che va scritto una volta sola per tutta la transazione, in `session.BeforeCommitAsync(...)`.
- **Quando non gira.** Le scritture senza entity: `BulkInsertAsync`, `BulkInsertIgnoreAsync`, `BulkInsertUnnestAsync`, `BulkCopyAsync`, `BulkUpsertAsync`, `DeleteWhereAsync`, `DeleteAllAsync()`, le query scritte a mano; le righe saltate da una variante o da un modificatore `Ignore`.
- **Registrazione.** Ogni `ICrudderHook` registrato nella dependency injection viene dato alla `CrudderFactory` di ogni registrazione, nell'ordine di registrazione; fuori dalla dependency injection passali a `new CrudderFactory(session, hooks: hooks)`. Un crudder riceve gli hook della sua factory quando viene creato, e non si possono cambiare dopo (`crudder.Hooks` è di sola lettura).

## Hook solo per alcune entity

Un hook viene dato a ogni crudder, e un crudder con almeno un hook scrive in un altro modo: apre una transazione propria quando il chiamante non ne ha una, conserva lo stato delle entity per ripristinarlo e calcola le colonne scritte, anche se poi l'hook ignora la scrittura. Un hook interessato a poche entity (una cronologia di alcune tabelle) dice quali con `AppliesTo`: un crudder tiene solo gli hook interessati alle sue entity, quando viene creato, e uno che non ne ha scrive come se non ci fossero hook.

```csharp
// un hook che registra solo le scritture delle entity Customer e Order
public sealed class ActivityLogHook : ICrudderHook
{
    private static readonly HashSet<Type> _logged = [typeof(Customer), typeof(Order)];

    public bool AppliesTo(Type entityType) => _logged.Contains(entityType);

    public Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken) => Task.CompletedTask;
}
```

`AppliesTo` viene chiesto una volta per ogni crudder creato, quindi deve essere veloce e rispondere sempre lo stesso per lo stesso tipo. Un hook che non lo definisce è interessato a ogni entity. `crudder.Hooks` elenca gli hook tenuti.

## Una voce per ogni transazione

Un hook che scrive per ogni riga dà una riga di log per ogni scrittura. Per scriverle insieme, alla fine della transazione, un hook raccoglie le scritture e chiede a `session.BeforeCommitAsync(...)` di scriverle subito prima del commit: fanno parte dello stesso commit. Dopo un rollback, `session.AfterRollbackAsync(...)` fa dimenticare all'hook le scritture raccolte, che sono state annullate.

```csharp
// Program.cs: scoped, così ogni richiesta raccoglie le sue scritture
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<ICrudderHook, ActivityHistoryHook>();

// un hook che raccoglie le scritture di una transazione e le scrive in un solo INSERT subito prima del suo commit
public sealed class ActivityHistoryHook : ICrudderHook
{
    private readonly List<CrudderChange> _pending = [];

    public async Task OnWrittenAsync(CrudderChange change, QuerySession session, CancellationToken cancellationToken)
    {
        // alla prima scrittura chiede di scrivere la cronologia prima del commit, quando ci saranno tutte le scritture, e di dimenticarle se la transazione viene annullata
        _pending.Add(change);
        if (_pending.Count == 1)
        {
            await session.BeforeCommitAsync(async ct =>
            {
                InsertQuery historyQuery = Query.InsertInto("activity_history");
                for (int index = 0; index < _pending.Count; index++)
                {
                    if (index > 0) historyQuery.NextRow();
                    historyQuery.Values(("table_name", _pending[index].Table.GetName()), ("action", _pending[index].Action.ToString()), ("row_key", string.Join(",", _pending[index].PrimaryKey)));
                }
                _pending.Clear();
                await session.ExecuteAsync(historyQuery, ct);
            }, cancellationToken);
            await session.AfterRollbackAsync(_ =>
            {
                _pending.Clear();
                return Task.CompletedTask;
            }, cancellationToken);
        }
    }
}
```

Fuori dalle tue transazioni un crudder con gli hook scrive in una transazione sua, quindi ogni chiamata del crudder dà un INSERT. Se la scrittura della cronologia fallisce, nulla della transazione viene confermato.
