# L'API delle query: INSERT, UPDATE, DELETE e lock

[English](../en/query-api-writes.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

## INSERT, UPDATE, DELETE

```csharp
UserTableMap u = new("u");
OrderTableMap o = new("o");

// due righe; le colonne della seconda riga possono essere in qualsiasi ordine
InsertQuery usersQuery = new InsertQuery()
    .Into(u)
    .Value(u.Id, 1)
    .Value(u.Email, "a@x.it")
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp())
    .NextRow()
    .Value(u.Email, "b@x.it")
    .Value(u.Id, 2)
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp());

// una riga per ogni elemento di una lista
List<Order> newOrders = [new() { Id = 10, Total = 20m }, new() { Id = 11, Total = 35m }];

InsertQuery ordersQuery = new InsertQuery()
    .Into(o)
    .Rows(newOrders, (row, order) => row.Value(o.Id, order.Id).Value(o.Total, order.Total));

// le righe di una query: INSERT INTO archive (id, email) SELECT ...
SelectQuery oldUsersQuery = new SelectQuery()
    .Select("id", "email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("created_at", new DateTime(2020, 1, 1), Operator.LessThan));

InsertQuery archiveQuery = new InsertQuery()
    .Into("archive")
    .Select(oldUsersQuery, "id", "email");

// la stessa email esiste già: si aggiorna la data di creazione (upsert), oppure si tiene la riga com'è
InsertQuery upsertQuery = new InsertQuery()
    .Into(u)
    .Value(u.Email, "a@x.it")
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp())
    .OnConflictUpdate([u.Email], u.CreatedAt);

InsertQuery ignoreQuery = new InsertQuery()
    .Into(u)
    .Value(u.Email, "a@x.it")
    .Value(u.CreatedAt, SqlExpression.CurrentTimestamp())
    .OnConflictIgnore(u.Email);

// salta le righe che il database rifiuta, come lo fa il database: INSERT IGNORE (MySQL, MariaDB), INSERT OR IGNORE (SQLite), ON CONFLICT DO NOTHING (PostgreSQL); rifiutato su SQL Server
InsertQuery skipQuery = new InsertQuery()
    .Into("users")
    .Values(("id", 1), ("email", "a@x.it"))
    .Ignore();

// le colonne della riga inserita, rilette (PostgreSQL, MariaDB, SQLite, SQL Server)
InsertQuery returningQuery = new InsertQuery()
    .Into("users")
    .Values(("email", "c@x.it"))
    .Returning("id");

// UPDATE e DELETE con le loro condizioni
UpdateQuery payQuery = new UpdateQuery()
    .Update("orders")
    .Set("status", "paid")
    .Set("updated_at", SqlExpression.CurrentTimestamp())
    .Where(new PredicateCollection().AddComparison("id", 10));

DeleteQuery cleanupQuery = new DeleteQuery()
    .From("sessions")
    .Where(new PredicateCollection().AddComparison("active", false));
```

Ogni valore di un INSERT sta accanto alla sua colonna: `Value(colonna, valore)` per una colonna di una mappa generata, che accetta solo un valore del suo tipo, oppure `Values(("nome", valore), ...)` per le colonne per nome. La prima riga decide le colonne; `NextRow()` inizia un'altra riga, che deve avere le stesse colonne, in qualsiasi ordine: una riga con una colonna in più o in meno viene rifiutata quando la query viene costruita. `Rows(elementi, (riga, elemento) => riga.Value(...))` aggiunge una riga per ogni elemento di una sequenza, dopo le righe aggiunte prima (`Rows(elementi, elemento => [("nome", valore), ...])` con le colonne per nome); la sequenza viene letta quando la query viene costruita, e un `Value` o un `Values` dopo di lei apre una riga nuova. In un UPDATE, `Set(colonna, valore)` controlla il tipo allo stesso modo. `INSERT ... SELECT` indica le sue colonne in `Select(query, colonne)`.

Un UPDATE o un DELETE senza condizioni viene rifiutato, a meno che tu non chiami `WithoutWhere()`. Su MySQL e MariaDB possono unire altre tabelle e usare `OrderBy` e `Limit`; su SQL Server possono unire altre tabelle e usare `Limit` da solo.

L'upsert lo scrive il dialetto: `ON DUPLICATE KEY UPDATE c = new.c` (MySQL 8.0.19+), `ON DUPLICATE KEY UPDATE c = VALUES(c)` (MariaDB), `ON CONFLICT (key) DO UPDATE SET c = EXCLUDED.c` (PostgreSQL e SQLite; su SQLite un `INSERT ... SELECT` con la clausola di conflitto legge la query come sottoquery, `SELECT * FROM (...) WHERE TRUE`, perché SQLite leggerebbe l'`ON` di `ON CONFLICT` come condizione di una join), `MERGE ... WITH (HOLDLOCK)` (SQL Server, che richiede le colonne della chiave e rifiuta la stessa chiave due volte in un'istruzione). `OnConflictIgnore()` salta solo i conflitti di chiave unica su ogni database (su SQL Server con le colonne della chiave); `Ignore()` usa la forma nativa del database, con il suo significato (vedi le varianti `Ignore` del crudder), e sull'UPDATE si scrive `UPDATE IGNORE` (MySQL, MariaDB) o `UPDATE OR IGNORE` (SQLite), rifiutato su PostgreSQL e SQL Server. `OnConflictUpdate([chiave], colonne)` prende prima le colonne della chiave univoca, tra parentesi quadre perché possono essere più di una, poi le colonne da aggiornare; le altre restano come sono nella riga esistente. Entrambi accettano le colonne di una mappa generata oppure, per nome, `OnConflictUpdate(["email"], "created_at")`.

## Lock, hint e tag

```csharp
// gli ordini da lavorare, bloccati fino alla fine della transazione
SelectQuery query = new SelectQuery()
    .Select("o.id")
    .From("orders", "o")
    .InnerJoin(("users", "u"), "id", "o.user_id")
    .Where(new PredicateCollection().AddComparison("o.status", "new"));
query.ForUpdate(LockWait.SkipLocked);                                                     // FOR UPDATE SKIP LOCKED; anche ForUpdate(), ForShare(LockWait.NoWait)
query.AddHint(OptimizerHint.MaxExecutionTime(1000), OptimizerHint.JoinOrder("o", "u"));   // optimizer hint di MySQL (Zenze.Providers.MySql)
query.AddTag("ReportService.MonthlyTotals");                                              // /* ReportService.MonthlyTotals */ SELECT ...
```

MySQL e MariaDB hanno anche i named lock sulla sessione: `await using MySqlNamedLock? held = await session.AcquireLockAsync("import", TimeSpan.FromSeconds(5));`, oppure `await session.RunLockedAsync("import", TimeSpan.FromSeconds(5), RunImportAsync)` per eseguire un lavoro tenendo il lock (restituisce false se l'attesa scade). Un nome oltre i 64 caratteri, il limite di MySQL, viene sostituito dal suo SHA-256.

Cosa accetta ogni database: vedi [Database e dialetti](databases-and-dialects.md#database-e-dialetti).
