# L'API delle query: SELECT, condizioni e join

[English](../en/query-api-select.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

## SELECT

```csharp
// i modi di scrivere le colonne di una SELECT, sugli ordini uniti ai loro utenti
OrderTableMap o = new("o");
UserTableMap u = new("u");

SelectQuery query = new SelectQuery()
    .Select(o.Id, o.Total.As("amount"))                 // colonne mappate, con un alias dove serve
    .Select("o.code")                                   // colonne per nome
    .Select(("o.created_at", "created"))                // colonne per nome, con un alias
    .Select(SqlExpression.Upper("u.name").As("name"))   // espressioni
    .SelectAllColumns(u)                                // u.*
    .SelectRaw("NOW() AS now")                          // testo grezzo, scritto così com'è
    .Select(SqlExpression.Value(42).As("answer"))       // un parametro come colonna
    .From(o)
    .InnerJoin(u, u.Id, o.UserId)
    .Distinct()
    .OrderBy("o.created_at", SortDirection.Descending)
    .Limit(20)
    .Offset(40);
```

`SelectCount()` aggiunge `COUNT(*)` alle colonne. `Clone()` copia una query; `CreateCountQuery()` la trasforma nel suo conteggio (`SELECT COUNT(*) FROM ...`, oppure su una tabella derivata quando DISTINCT, GROUP BY o UNION cambiano le righe).

## Condizioni

Una condizione è una `PredicateCollection`: una o più condizioni unite da `AND` e `OR`, che Zenze scrive con i loro parametri. Lo stesso oggetto va ovunque l'SQL prenda una condizione:

| Dove | Codice |
|---|---|
| `WHERE` di SELECT, UPDATE, DELETE | `query.Where(condition)`, `Where(w => w.Add...(...))` |
| `HAVING` | `query.Having(condition)`, `Having(h => h.Add...(...))` |
| `ON` di una join | `query.InnerJoin(u, condition)`, e le altre join |
| `CASE WHEN` | `SqlExpression.Case().When(condition, result)`, `SqlExpression.If(condition, whenTrue, whenFalse)` |
| Crudder | `SelectWhereAsync(condition)`, `CountWhereAsync(condition)`, `DeleteWhereAsync(condition)`... |

### Creare una condizione

Una condizione si crea in uno di due modi, che costruiscono lo stesso oggetto:

- **Da una colonna.** Una colonna mappata (`o.Status`) o un'espressione (`SqlExpression.Lower("u.email")`) ha un metodo per ogni operatore SQL, che restituisce una condizione nuova: `o.Status.EqualTo("paid")`. Ogni chiamata restituisce una collezione nuova: per unire due condizioni aggiungi una all'altra (`a.AddAnd(b)`, che modifica `a`) o aggiungile a una collezione padre (`new PredicateCollection().Add(a).AddAnd(b)`, che lascia `a` e `b` come sono). È la forma per le condizioni che conosci quando scrivi il codice. Su una colonna di una mappa generata il valore deve avere il tipo della colonna, quindi `o.Total.GreaterThan("abc")` non compila, e un'enumerazione viene scritta come il suo testo: `u.Status.EqualTo(UserEnums.Status.Active)`, anche in `SqlExpression.Case(u.Status).When(...)`. Una colonna che accetta NULL si confronta con valori e colonne del suo tipo senza NULL (una foreign key `int?` con una chiave `int`, un `int[]` in `In`). Una colonna per nome o un'espressione senza tipo (`SqlExpression.Column("o.total")`, una funzione, `SqlExpression.Value(x)`) accetta qualsiasi valore, senza il controllo del tipo e la conversione; `.As<T>()` dà un tipo a un'espressione, ad esempio `SqlExpression.Sum(o.Total).As<decimal>().GreaterThan(1000m)`.
- **Da una collezione vuota.** `new PredicateCollection()` è vuota; ogni metodo `Add...` le aggiunge una condizione, unita alla precedente con `AND`, o con `OR` nella sua variante `...Or`, e restituisce la stessa collezione, così le chiamate si possono concatenare. La colonna può essere un nome (`"o.status"`) o una mappa (`o.Status`). È la forma per le condizioni costruite un pezzo alla volta, come i filtri di una richiesta, e per ciò che non ha un metodo sulla colonna: il confronto tra due colonne (`AddRelation`), `EXISTS`, l'SQL scritto a mano.

```csharp
OrderTableMap o = new("o");

// la stessa condizione nelle due forme: o.status = @p0 AND o.total > @p1
PredicateCollection fromColumns = o.Status.EqualTo("paid").AddAnd(o.Total.GreaterThan(100));

PredicateCollection fromCollection = new PredicateCollection()
    .AddComparison(o.Status, "paid")
    .AddComparison(o.Total, 100, Operator.GreaterThan);

// l'una o l'altra va nel WHERE di una query
SelectQuery paidQuery = Query
    .Select(o.Id)
    .From(o)
    .Where(fromColumns);
```

### Le condizioni di una colonna

| Codice | SQL (MySQL) |
|---|---|
| `o.Status.EqualTo("paid")` | `o.status = @p0` |
| `o.Status.NotEqualTo("paid")` | `o.status <> @p0` |
| `o.Total.GreaterThan(100)` | `o.total > @p0` |
| `o.Total.GreaterThanOrEqualTo(100)` | `o.total >= @p0` |
| `o.Total.LessThan(100)` | `o.total < @p0` |
| `o.Total.LessThanOrEqualTo(100)` | `o.total <= @p0` |
| `o.Id.In(new[] { 1, 2, 3 })` | `o.id IN (@p0, @p1, @p2)` |
| `o.Id.NotIn(paymentsQuery)` | `o.id NOT IN (SELECT ...)` |
| `o.Code.Like("X%")` | `o.code LIKE @p0` |
| `o.Code.NotLike("X!%%", '!')` | `o.code NOT LIKE @p0 ESCAPE '!'` |
| `o.CreatedAt.Between(from, to)` | `o.created_at BETWEEN @p0 AND @p1` |
| `o.CreatedAt.NotBetween(from, to)` | `o.created_at NOT BETWEEN @p0 AND @p1` |
| `o.DeletedAt.IsNull()` | `o.deleted_at IS NULL` |
| `o.DeletedAt.IsNotNull()` | `o.deleted_at IS NOT NULL` |

### I metodi di una collezione

| Codice | SQL (MySQL) |
|---|---|
| `AddComparison("o.status", "paid")` | `o.status = @p0` |
| `AddComparison("o.total", 100, Operator.GreaterThanOrEqual)` | `o.total >= @p0` |
| `AddComparison("o.id", new[] { 1, 2, 3 }, Operator.In)` | `o.id IN (@p0, @p1, @p2)` |
| `AddComparison("o.id", paymentsQuery, Operator.In)` | `o.id IN (SELECT p.order_id FROM payments AS p)` |
| `AddBetween("o.created_at", from, to)` | `o.created_at BETWEEN @p0 AND @p1` |
| `AddIsNull("o.deleted_at")` | `o.deleted_at IS NULL` |
| `AddLike("u.name", "%50\\%%", '\\')` | `u.name LIKE @p0 ESCAPE '\\'` |
| `AddRelation("o.user_id", "u.id")` | `o.user_id = u.id` |
| `AddExists(paymentsQuery)` | `EXISTS (SELECT p.order_id FROM payments AS p)` |
| `AddRaw("o.total > o.paid")` | `o.total > o.paid` |
| `AddNested(condition)` | `(...)`, vedi sotto |

Ogni metodo che prende una colonna la prende come nome o come mappa; con una colonna di una mappa generata il valore deve avere il suo tipo, come nella forma per colonna. `AddRelation` confronta due colonne senza controllarne i tipi; `a.EqualTo(b)` e le join su due colonne tipizzate controllano che abbiano lo stesso tipo (o lo stesso tipo con e senza NULL). Ogni metodo ha una variante `...Or`, unita alla condizione precedente con `OR`, e una variante `...And`, uguale al metodo; `AddNotLike`, `AddNotBetween`, `AddIsNotNull` e `AddNotExists` completano l'elenco. Con `LikePattern.Escape` e un carattere di escape, i `%`, `_` e `[` (un carattere jolly su SQL Server) di un testo cercato dall'utente valgono come testo, non come caratteri jolly.

L'operatore di `AddComparison` è un valore dell'enum `Operator`, `Equals` se omesso (`AddRelation`, che confronta due colonne, prende gli operatori di confronto e `Like`/`NotLike`, e rifiuta gli altri); ognuno ha il suo metodo nella forma per colonna:

| `Operator` | SQL (MySQL) | Forma per colonna | Valore |
|---|---|---|---|
| `Equals` | `o.total = @p0` | `EqualTo` | un valore: con `null` la condizione non è mai vera, usa `IsNull` |
| `NotEquals` | `o.total <> @p0` | `NotEqualTo` | un valore |
| `GreaterThan` | `o.total > @p0` | `GreaterThan` | un valore |
| `GreaterThanOrEqual` | `o.total >= @p0` | `GreaterThanOrEqualTo` | un valore |
| `LessThan` | `o.total < @p0` | `LessThan` | un valore |
| `LessThanOrEqual` | `o.total <= @p0` | `LessThanOrEqualTo` | un valore |
| `Like` | `o.code LIKE @p0` | `Like` | un pattern, con `%` e `_` |
| `NotLike` | `o.code NOT LIKE @p0` | `NotLike` | un pattern |
| `In` | `o.id IN (@p0, @p1, @p2)` | `In` | una lista (un parametro per elemento; una lista vuota dà `1 = 0`, mai vera), una query o un valore singolo |
| `NotIn` | `o.id NOT IN (@p0, @p1, @p2)` | `NotIn` | come `In`; una lista vuota dà `1 = 1`, sempre vera, e con un `NULL` nella lista non è mai vera |
| `IsNull` | `o.deleted_at IS NULL` | `IsNull` | nessuno: il valore viene ignorato |
| `IsNotNull` | `o.deleted_at IS NOT NULL` | `IsNotNull` | nessuno: il valore viene ignorato |

### AND, OR e parentesi

I metodi `Add...` scrivono le condizioni in ordine, senza parentesi, e l'SQL valuta `AND` prima di `OR`. Per raggruppare delle condizioni aggiungi una collezione con `Add`, `AddAnd` o `AddOr`: va tra parentesi quando ha più di una condizione, e una condizione sola viene aggiunta così com'è. `AddNested`, `AddNestedAnd` e `AddNestedOr` fanno lo stesso, ma sempre tra parentesi. Per unire due collezioni aggiungile a una collezione padre, come mostra la tabella: `new PredicateCollection().Add(a).AddAnd(b)`.

Nella tabella `a`, `b`, `c` e `d` sono quattro condizioni: `a` è `o.status = @p0`, `b` è `o.total > @p1`, `c` è `u.country = @p2`, `d` è `o.deleted_at IS NULL`.

| SQL | Dalle colonne | Da una collezione |
|---|---|---|
| `a AND b` | `a.AddAnd(b)` | `.AddComparison("o.status", "paid").AddComparison("o.total", 100, Operator.GreaterThan)` |
| `a OR b` | `a.AddOr(b)` | `.AddComparison("o.status", "paid").AddComparisonOr("o.total", 100, Operator.GreaterThan)` |
| `a AND b AND c` | `a.AddAnd(b).AddAnd(c)` | tre `Add...` di seguito |
| `(a OR b) AND c` | `new PredicateCollection().Add(a.AddOr(b)).AddAnd(c)` | `.AddNested(a.AddOr(b)).AddComparison("u.country", "IT")` |
| `a AND (b OR c)` | `a.AddAnd(b.AddOr(c))` | `.AddComparison("o.status", "paid").AddNested(b.AddOr(c))` |
| `(a AND b) OR (c AND d)` | `new PredicateCollection().Add(a.AddAnd(b)).AddOr(c.AddAnd(d))` | `.AddNested(a.AddAnd(b)).AddNestedOr(c.AddAnd(d))` |
| `a OR b AND c`, cioè `a OR (b AND c)` | `a.AddOr(b.AddAnd(c))` | `.AddComparison("o.status", "paid").AddComparisonOr("o.total", 100, Operator.GreaterThan).AddComparison("u.country", "IT")` |

L'ultima riga è quella a cui fare attenzione: metodi `Add...` che mescolano `AND` e `OR` senza `AddNested` seguono la precedenza dell'SQL, non l'ordine delle chiamate.

### Aggiungere condizioni a una query

Una query parte con una condizione vuota per il suo `WHERE` e una per il suo `HAVING`: `GetWhere()` e `GetHaving()` le restituiscono, per aggiungere condizioni con i metodi `Add...`. `Where(condition)` e `Having(condition)` impostano la condizione della query: una seconda chiamata sostituisce la prima, e una condizione vuota (`Where(new PredicateCollection())`) la toglie. Per unire delle condizioni costruisci quella che vuoi e passala una volta sola: `.Where(new PredicateCollection().Add(a).AddAnd(b))`. La query tiene la collezione che passi, non una copia: dopo `Where(condition)`, `GetWhere()` restituisce quello stesso oggetto, quindi aggiungerci qualcosa cambia `condition`. `Where(w => ...)` e `Having(h => ...)` impostano la condizione senza uscire dalla catena: la funzione riceve la condizione attuale e restituisce quella da usare, ad esempio `.Where(w => w.AddComparison("o.status", "paid").AddIsNull("o.deleted_at"))`. Una condizione vuota non scrive il `WHERE`. Le condizioni vengono lette quando la query viene costruita, quindi si scrivono anche quelle aggiunte dopo alla condizione della query (quella passata o quella di `GetWhere()`).

```csharp
// i filtri di una richiesta, aggiunti solo se presenti
string? status = "paid";
string? search = "50%";

SelectQuery query = new SelectQuery()
    .Select("o.id")
    .From("orders", "o")
    .InnerJoin(("users", "u"), "id", "o.user_id");
PredicateCollection where = query.GetWhere();
if (status != null) where.AddComparison("o.status", status);
if (search != null) where.AddLike("u.name", $"%{LikePattern.Escape(search, '\\')}%", '\\');
where.AddIsNull("o.deleted_at");
```

## Join

Una join prende la tabella, per mappa o per nome con il suo alias, e la condizione: due colonne, oppure una collezione di condizioni per tutto il resto.

Due colonne tipizzate, come quelle delle mappe generate, devono avere lo stesso tipo .NET, anche quando una delle due accetta NULL: `InnerJoin(u, u.Id, o.UserId)` compila con una chiave `int` e una chiave esterna `int?`, `InnerJoin(u, u.Email, o.UserId)` no, e nemmeno un `int` con un `long` o due enumerazioni diverse. Una colonna per nome o un'espressione senza tipo si unisce a qualunque colonna. Per confrontare di proposito colonne di tipi diversi si passa la condizione: `InnerJoin(u, new PredicateCollection().AddRelation(u.Id, o.UserId))`. Una colonna tenuta in una variabile di tipo `ColumnMapBase`, senza il suo tipo .NET, si unisce a una colonna per nome o a un'espressione senza tipo, e per il resto si usa `AddRelation`.

```csharp
OrderTableMap o = new("o");
UserTableMap u = new("u");

// gli ordini con il loro cliente e, se ci sono, i loro pagamenti
SelectQuery query = Query
    .Select(o.Id, u.Email)
    .From(o)
    .InnerJoin(u, u.Id, o.UserId)
    .LeftJoin(("payments", "p"), "order_id", "o.id");
```

| Codice | SQL (MySQL) |
|---|---|
| `InnerJoin(u, u.Id, o.UserId)` | `INNER JOIN users AS u ON u.id = o.user_id` |
| `InnerJoin(("users", "u"), "id", "o.user_id")` | `INNER JOIN users AS u ON u.id = o.user_id` |
| `LeftJoin(("payments", "p"), "order_id", "o.id")` | `LEFT JOIN payments AS p ON p.order_id = o.id` |
| `RightJoin(("payments", "p"), "order_id", "o.id")` | `RIGHT JOIN payments AS p ON p.order_id = o.id` |
| `Join(JoinType.Left, ("payments", "p"), new PredicateCollection().AddRelation("p.order_id", "o.id").AddComparison("p.amount", 0, Operator.GreaterThan))` | `LEFT JOIN payments AS p ON p.order_id = o.id AND p.amount > @p0` |
| `CrossJoin(("calendar", "d"))` | `CROSS JOIN calendar AS d` |
| `InnerJoin((totalsQuery, "t"), "user_id", "o.user_id")` | `INNER JOIN (SELECT user_id FROM orders) AS t ON t.user_id = o.user_id` |
| `InnerJoin(("users", "u"), "id", "o.user_id").AddTableHint("u", IndexHint.Force("idx_users").ForJoin())` | `INNER JOIN users AS u FORCE INDEX FOR JOIN (idx_users) ON u.id = o.user_id` |

`FullJoin` scrive `FULL JOIN` su PostgreSQL, SQLite e SQL Server (MySQL e MariaDB non lo hanno). `totalsQuery` è una qualsiasi `SelectQuery`, usata come tabella derivata. Gli index hint (`IndexHint.Use`, `Force`, `Ignore` di `Zenze.Providers.MySql.Indexes`) si aggiungono a una tabella della query, in `From` o in una join, con `AddTableHint("o", IndexHint.Force("idx_users"))` (per alias, nome o mappa); esistono solo su MySQL e MariaDB, mentre SQL Server ha i suoi (`TableHint` di `Zenze.Providers.SqlServer`).
