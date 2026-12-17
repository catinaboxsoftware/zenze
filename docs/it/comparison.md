# Zenze, EF Core e Dapper

[English](../en/comparison.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

Un confronto onesto: cosa fa meglio ciascuno e cosa Zenze non fa. I numeri delle prestazioni sono in [Prestazioni](performance.md#prestazioni), misurati da un benchmark che fa parte di questo repository.

| | EF Core | Dapper | Zenze |
|---|---|---|---|
| Approccio | ORM: code first o database first, LINQ | SQL scritto a mano, righe trasformate in oggetti | database first: query builder dalla forma dell'SQL e CRUD generato dallo schema |
| Come scrivi una query | LINQ, tradotto in SQL da EF | testo SQL | metodi fluenti con i nomi delle clausole SQL, oppure testo SQL |
| L'SQL che viene eseguito | scritto da EF: a volte complesso (split query, subquery correlate) | esattamente il tuo | il tuo, tramite il builder; le query dei crudder sono marcate con il metodo che le ha eseguite |
| Nomi di tabelle e colonne controllati dal compilatore | sì, dal modello | no, sono stringhe | sì, dalle mappe generate (le stringhe restano possibili) |
| Righe in oggetti | automatico: entity e proiezioni | automatico per nome di colonna, con codice generato a runtime | entity generate; DTO e record per nome di colonna, oppure letti con una funzione che scrivi tu |
| Tracciamento delle modifiche | tutto il grafo, nel contesto | nessuno | ogni entity tiene traccia delle colonne modificate; niente grafo, niente contesto |
| Relazioni | navigation, `Include`, lazy loading | multi-mapping a mano | metodi generati per leggere le righe correlate tramite foreign key; join esplicite |
| Insert con rilettura di chiave e default | sì | a mano | sì, anche delle colonne generate e con `ON UPDATE` |
| Molte righe | `AddRange` e `SaveChanges`, a batch | `Execute` con una lista: un comando per riga, senza batch | `InsertManyAsync` (a batch, chiavi rilette) e `BulkInsertAsync` (`INSERT` su più righe) |
| Funzionalità dei database | tramite il provider, in parte | qualsiasi, come SQL a mano | nel dialetto: upsert, `RETURNING`, window function, `GROUPING SETS`, lock, optimizer hint, named lock di MySQL |
| Schemi e tenant | schema nel modello, connessione per contesto | a mano | schema di ogni tabella scelto a runtime, registrazioni con chiave e per scope, un pool per server |
| Hook | molti interceptor | nessuno | `ICrudderHook` dopo ogni scrittura di una entity, `AfterCommitAsync` |
| Migrazioni | sì, generate dal modello | no | script SQL scritti da te, applicati con `Zenze.Migrations` (facoltativo): la fonte di verità è lo schema, non un modello |
| Database | molti provider (SQL Server, PostgreSQL, MySQL, SQLite, Oracle, Cosmos DB...) | qualsiasi driver ADO.NET | MySQL, MariaDB, PostgreSQL, SQLite, SQL Server; `Zenze.Ado` funziona con qualsiasi driver ADO.NET |
| Test | provider in memoria e SQLite | database vero | database vero (un file SQLite solo per un'applicazione su SQLite) |
| Velocità | riferimento | vicina ad ADO.NET puro | legge come Dapper; scrive dal 4 al 20% più lentamente di Dapper sui server (rilegge la riga); fino al 50% di tempo in meno di EF Core tuned nelle scritture su MySQL, MariaDB e SQLite; vedi [Prestazioni](performance.md#prestazioni) |
| Maturità ed ecosistema | molto maturo, grande ecosistema, strumenti e documentazione | molto maturo, molto diffuso | giovane (0.x): l'API può ancora cambiare, comunità piccola, documentato da questo README |

**Quando Zenze non è la scelta giusta.** Vuoi LINQ, le navigation property o il lazy loading (Zenze è un micro ORM: le join si scrivono esplicitamente); ti serve Oracle; ti appoggi ai test in memoria; ti serve la concorrenza ottimistica integrata; vuoi trasformare le colonne JSON in oggetti automaticamente; ti serve una libreria con anni di produzione alle spalle.

**Quando Zenze è adatto.** Vuoi scrivere e leggere l'SQL che viene eseguito, con i nomi controllati dal compilatore; il tuo team o il tuo DBA rivede le query; lavori su MySQL, MariaDB, PostgreSQL, SQLite o SQL Server e vuoi usarne le funzionalità; vuoi un CRUD tipizzato senza contesto, con le modifiche scritte colonna per colonna; ti servono schemi o tenant scelti a runtime.
