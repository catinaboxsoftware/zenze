# L'API delle query: le basi

[English](../en/query-api-basics.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

Questa sezione presenta il query builder un concetto alla volta: che cos'è una query, come la crei, come diventa l'SQL di un database (il dialetto), come la esegui, e poi ogni parte delle istruzioni.


## Che cos'è una query

Una query è un oggetto che descrive un'istruzione: la crei, aggiungi le sue clausole con i metodi che portano il loro nome (`Select`, `From`, `InnerJoin`, `Where`, `GroupBy`, `Having`, `OrderBy`, `Limit`, `Into`, `Values`, `Update`, `Set`...), e Zenze ne scrive l'SQL solo quando viene eseguita o quando glielo chiedi. Fino a quel momento la query non è legata a nessun database.

I tipi stanno in questi namespace:

```csharp
using Zenze.Queries.Statements;    // le query e Query
using Zenze.Queries.Clauses;       // JoinType, SortDirection
using Zenze.Queries.Modifiers;     // LockWait, OptimizerHint
using Zenze.Queries.Sessions;      // QuerySession e la registrazione dei servizi
using Zenze.Queries.Expressions;   // SqlExpression (funzioni, CASE...) e SqlWindow (window function)
using Zenze.Queries.Predicates;    // PredicateCollection, Operator, LikePattern
using Zenze.Providers.MySql;       // MySqlDialect, e le funzioni e gli hint di MySQL e MariaDB (JsonExtract, GroupConcat, OptimizerHint.MaxExecutionTime...)
using Zenze.Providers.MySql.Indexes; // gli hint sugli indici (IndexHint)
```

## Creare una query

Una query parte dal suo tipo (`new SelectQuery()`, `new InsertQuery()`...) oppure da `Query`, con l'istruzione che scrive; le due forme costruiscono la stessa query. Tabelle e colonne si possono scrivere come stringhe (`"o.total"`) o come le mappe generate dallo scaffold (`o.Total`, vedi [La TableMap](parts-of-the-orm.md#la-tablemap)); i valori diventano sempre parametri, le espressioni vengono scritte così come sono.

```csharp
// le mappe delle tabelle (generate dallo scaffold in Per iniziare)
OrderTableMap o = new("o");
UserTableMap u = new("u");
SessionTableMap s = new("s");

// una query per ogni istruzione, iniziata da Query
SelectQuery recentQuery = Query
    .Select(o.Id, o.Total)
    .From(o)
    .Where(o.Status.EqualTo("new"));

InsertQuery insertQuery = Query
    .InsertInto(u)
    .Value(u.Id, 1)
    .Value(u.Email, "a@x.it");

UpdateQuery updateQuery = Query
    .Update(o)
    .Set(o.Status, "paid")
    .Where(o.Id.EqualTo(42));

DeleteQuery deleteQuery = Query
    .DeleteFrom(s)
    .Where(s.Active.EqualTo(false));

// la stessa SELECT iniziata dal suo tipo
SelectQuery sameQuery = new SelectQuery()
    .Select(o.Id, o.Total)
    .From(o)
    .Where(o.Status.EqualTo("new"));
```

Se la tua applicazione ha già un suo tipo `Query`, qualifica uno dei due o usa un alias (`using ZenzeQuery = Zenze.Queries.Statements.Query;`).

I metodi registrano solo quello che passi e controllano subito i loro argomenti; i nomi delle tabelle e delle colonne mappate e le sequenze (gli elementi di `Rows`, le liste di `In`, le collezioni di condizioni) vengono letti quando la query viene costruita.

## Il dialetto: da una query all'SQL di un database

Ogni database scrive l'SQL a modo suo: virgolette, paginazione, funzioni, upsert, lock. L'oggetto che sa come farlo è il dialetto, uno per database, dal suo pacchetto: `MySqlDialect.Instance` (Zenze.Providers.MySql), `MariaDbDialect.Instance` (Zenze.Providers.MariaDb), `PostgreSqlDialect.Instance` (Zenze.Providers.PostgreSql), `SqliteDialect.Instance` (Zenze.Providers.Sqlite), `SqlServerDialect.Instance` (Zenze.Providers.SqlServer). Una query riceve il dialetto solo quando viene trasformata in SQL, quindi lo stesso oggetto query può essere scritto per database diversi.

Per vedere l'SQL di una query senza eseguirla, passa un dialetto a `GetQuery`: restituisce il testo e i suoi parametri.

```csharp
SelectQuery italiansQuery = Query
    .Select("id", "email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("country", "IT"));

// la stessa query scritta per due database
// SELECT `id`, `email` FROM `users` WHERE `country` = @p0
(string mySql, Dictionary<string, object?> parameters) = italiansQuery.GetQuery(MySqlDialect.Instance);
(string postgreSql, _) = italiansQuery.GetQuery(PostgreSqlDialect.Instance);   // SELECT "id", "email" FROM "users" WHERE "country" = @p0
```

Il testo è su una riga, come viene eseguito e come compare nei log. Per leggere una query lunga, chiedi `QueryFormat.Indented`: una clausola per riga e le sottoquery rientrate. Cambia solo l'impaginazione, l'SQL e i parametri sono gli stessi, quindi le query eseguite da Zenze restano compatte.

```csharp
SelectQuery paidQuery = Query
    .Select("p.order_id")
    .From("payments", "p");

SelectQuery ordersQuery = Query
    .Select("o.id", "o.total")
    .From("orders", "o")
    .InnerJoin(("users", "u"), "id", "o.user_id")
    .Where(new PredicateCollection().AddComparison("o.id", paidQuery, Operator.In))
    .OrderBy("o.id");

// SELECT `o`.`id`, `o`.`total`
// FROM `orders` AS `o`
// INNER JOIN `users` AS `u` ON `u`.`id` = `o`.`user_id`
// WHERE `o`.`id` IN (
//     SELECT `p`.`order_id`
//     FROM `payments` AS `p`
// )
// ORDER BY `o`.`id` ASC
(string indented, _) = ordersQuery.GetQuery(MySqlDialect.Instance, QueryFormat.Indented);
```

## Eseguire una query

Una query viene eseguita su una `QuerySession`: una sessione con una connessione e il suo dialetto, che scrive la query con quel dialetto e la esegue. In un'applicazione la sessione di ogni richiesta arriva dalla dependency injection (vedi [Registra Zenze](../../README.it.md#3-registra-zenze)); fuori la crei su una data source e un dialetto.

```csharp
// una sessione su una data source MySQL, con il dialetto MySQL
await using MySqlDataSource dataSource = new("Server=localhost;Database=shop;User ID=app;Password=...");
await using QuerySession session = new(dataSource, MySqlDialect.Instance);

// righe lette con una funzione, uno scalare, un comando che modifica righe
SelectQuery emailsQuery = Query
    .Select("email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("country", "IT"));
List<string> emails = await session.GetRowsAsync(emailsQuery, reader => reader.GetString(0));

SelectQuery countQuery = new SelectQuery()
    .SelectCount()
    .From("users");
long users = await session.GetScalarAsync<long>(countQuery);

UpdateQuery closeQuery = Query
    .Update("sessions")
    .Set("active", false)
    .Where(new PredicateCollection().AddComparison("user_id", 7));
int closed = await session.ExecuteAsync(closeQuery);
```

La sessione legge una query anche con `GetReaderAsync`, `GetDataTableAsync`, `GetDataSetAsync` e `GetDataRowViewAsync`, e `session.Dialect` è il dialetto con cui scrive. Per ramificare sul database, `session.Provider` è `DatabaseProvider.MySql`, `MariaDb`, `PostgreSql`, `Sqlite` o `SqlServer` (`Other` per i dialetti di altri pacchetti): `if (session.Provider == DatabaseProvider.PostgreSql)`.
