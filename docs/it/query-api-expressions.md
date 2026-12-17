# L'API delle query: espressioni, finestre, raggruppamenti e CTE

[English](../en/query-api-expressions.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

## Espressioni e funzioni

Le espressioni vanno dove va una colonna: in `Select` (con `As` per l'alias), `Where`, `GroupBy`, `OrderBy`, `Set`. I loro argomenti possono essere nomi di colonne, colonne mappate o altre espressioni; i valori diventano parametri. Nell'aritmetica (`Add`, `Subtract`, `Multiply`, `Divide`) una stringa è il nome di una colonna e un numero è un parametro: `Add("o.total", "o.paid")` somma due colonne e `Add("o.total", 10)` somma un parametro; un valore di un altro tipo non compila.

```csharp
OrderTableMap o = new("o");

// il totale degli ordini di ogni utente, arrotondato
SelectQuery query = Query
    .Select(o.UserId, SqlExpression.Round(SqlExpression.Sum(o.Total), 2).As("total"))
    .From(o)
    .GroupBy(o.UserId);
```

| Codice | SQL (MySQL) |
|---|---|
| `SqlExpression.Count()` | `COUNT(*)` |
| `SqlExpression.Count("o.id", distinct: true)` | `COUNT(DISTINCT o.id)` |
| `SqlExpression.Sum("o.total")` | `SUM(o.total)` |
| `SqlExpression.Avg("o.total")` | `AVG(o.total)` |
| `SqlExpression.Min("o.total"), SqlExpression.Max("o.total")` | `MIN(o.total), MAX(o.total)` |
| `SqlExpression.Upper("u.name"), SqlExpression.Lower("u.name")` | `UPPER(u.name), LOWER(u.name)` |
| `SqlExpression.Trim("u.name")` | `TRIM(u.name)` |
| `SqlExpression.Length("u.name")` | `CHAR_LENGTH(u.name)` |
| `SqlExpression.Substring("u.name", 1, 3)` | `SUBSTRING(u.name, 1, 3)` |
| `SqlExpression.Concat("u.name", "u.surname")` | `CONCAT(u.name, u.surname)` |
| `SqlExpression.Concat(SqlExpression.Column("u.name"), SqlExpression.Value(" "), SqlExpression.Column("u.surname"))` | `CONCAT(u.name, @p0, u.surname)` |
| `SqlExpression.Coalesce("u.nickname", "anonymous")` | `COALESCE(u.nickname, @p0)` |
| `SqlExpression.NullIf("o.code", "")` | `NULLIF(o.code, @p0)` |
| `SqlExpression.Round("o.total", 2)` | `ROUND(o.total, 2)` |
| `SqlExpression.Abs("o.total")` | `ABS(o.total)` |
| `SqlExpression.Mod("o.id", 2)` | `MOD(o.id, @p0)` |
| `SqlExpression.CurrentDate(), SqlExpression.CurrentTimestamp()` | `CURRENT_DATE, CURRENT_TIMESTAMP` |
| `SqlExpression.Cast("o.total", "DECIMAL(10, 2)")` | `CAST(o.total AS DECIMAL(10, 2))` |
| `SqlExpression.Year("o.created_at")`, `Month`, `Day`, `Hour`, `Minute`, `Second` | `YEAR(o.created_at)` in MySQL e MariaDB, `CAST(EXTRACT(YEAR FROM o.created_at) AS integer)` in PostgreSQL, `CAST(strftime('%Y', o.created_at) AS INTEGER)` in SQLite, `YEAR(o.created_at)` e `DATEPART(hour, ...)` in SQL Server |
| `SqlExpression.Cast("o.id", SqlDataType.Text)` | `CAST(o.id AS CHAR)` in MySQL e MariaDB, `CAST(o.id AS text)` in PostgreSQL, `CAST(o.id AS TEXT)` in SQLite, `CAST(o.id AS nvarchar(max))` in SQL Server |
| `SqlExpression.Multiply("i.price", "i.qty")` | `i.price * i.qty` |
| `SqlExpression.Add("o.total", 10)` | `o.total + @p0` |
| `SqlExpression.Subtract("o.total", "o.paid")` | `o.total - o.paid` |
| `SqlExpression.Divide(SqlExpression.Add("o.total", 10), 2)` | `(o.total + @p0) / @p1` |
| `SqlExpression.Case().When(w => w.AddComparison("o.total", 100, Operator.GreaterThan), "big").Else("small")` | `CASE WHEN o.total > @p0 THEN @p1 ELSE @p2 END` |
| `SqlExpression.Case("o.status").When("paid", 1).Else(0)` | `CASE o.status WHEN @p0 THEN @p1 ELSE @p2 END` |
| `SqlExpression.If(o.Total.GreaterThan(100), "big", "small")` | `CASE WHEN o.total > @p0 THEN @p1 ELSE @p2 END` |
| `SqlExpression.Func("my_schema.my_function", SqlExpression.Column("o.id"), SqlExpression.Value(1))` | `my_schema.my_function(o.id, @p0)` |
| `SqlExpression.Column("o.total")` | `o.total` |
| `SqlExpression.Value(3)` | `@p0` |
| `SqlExpression.Int(3)` | `3`, un intero scritto come letterale: nessun parametro, ad esempio per un lungo elenco `IN` o per l'ancora di una CTE ricorsiva |
| `SqlExpression.Raw("NOW()")` | `NOW()` |
| `SqlExpression.Subquery(query)` | `(SELECT ...)`, una select usata come valore |

Le parti di una data restituiscono un intero su ogni database. `SqlDataType` (`Text`, `Integer`, `Decimal`, `Date`, `DateTime`) converte a un tipo che hanno tutti i database, scritto con il suo nome: `CHAR`, `SIGNED`, `DECIMAL(65, 30)`, `DATE` e `DATETIME` in MySQL e MariaDB; `text`, `bigint`, `numeric`, `date` e `timestamp` in PostgreSQL; `TEXT`, `INTEGER` e `NUMERIC` in SQLite, che scrive date e timestamp con `date(x)` e `datetime(x)`; `nvarchar(max)`, `bigint`, `decimal(38, 10)`, `date` e `datetime2` in SQL Server. Il cast con un nome di tipo scritto a mano, `Cast("o.total", "DECIMAL(10, 2)")`, resta per i tipi che ha un solo database.

Una sottoquery in SELECT o in WHERE può riferirsi all'alias della query esterna nominando le sue colonne con esso (`AddRelation("r.task_id", "t.task_id")` dentro una sottoquery di una query su `task AS t`).

Gli argomenti di funzioni, operazioni, `CASE` e finestre sono espressioni: una colonna, una funzione, un valore, un'operazione. Una select è un'espressione solo attraverso `SqlExpression.Subquery(query)`, che la scrive tra parentesi: `SqlExpression.Func("COALESCE", SqlExpression.Subquery(latestQuery), SqlExpression.Value(0))`. La query deve restituire una colonna, e al più una riga dove il database lo richiede.

Il dialetto scrive ogni funzione nella sua sintassi (ad esempio `CONCAT(a, b)` di MySQL su PostgreSQL è `(a || b)`); l'aritmetica annidata prende le sue parentesi. I pacchetti dei database aggiungono le loro funzioni, come membri statici: `SqlExpression.JsonExtract("data", "$.city")`, `SqlExpression.GroupConcat("name", distinct: true).OrderBy("name").Separator(", ")`, `SqlExpression.DateFormat(...)` (MySQL, MariaDB).

## Window function

Una window function è un'espressione con `Over` e una finestra costruita con `SqlWindow`; le funzioni che esistono solo con una finestra si chiamano `...Over`.

```csharp
OrderTableMap o = new("o");

// ogni ordine con la sua posizione tra gli ordini del suo utente, dal più recente
SelectQuery query = Query
    .Select(o.Id, SqlExpression.RowNumberOver(SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at", SortDirection.Descending)).As("position"))
    .From(o);
```

| Codice | SQL (MySQL) |
|---|---|
| `SqlExpression.Sum("o.total").Over(SqlWindow.PartitionBy("o.user_id"))` | `SUM(o.total) OVER (PARTITION BY o.user_id)` |
| `SqlExpression.RowNumberOver(SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at", SortDirection.Descending))` | `ROW_NUMBER() OVER (PARTITION BY o.user_id ORDER BY o.created_at DESC)` |
| `SqlExpression.RankOver(SqlWindow.OrderBy("o.total", SortDirection.Descending))` | `RANK() OVER (ORDER BY o.total DESC)` |
| `SqlExpression.DenseRankOver(SqlWindow.OrderBy("o.total"))` | `DENSE_RANK() OVER (ORDER BY o.total ASC)` |
| `SqlExpression.NtileOver(4, SqlWindow.OrderBy("o.total"))` | `NTILE(4) OVER (ORDER BY o.total ASC)` |
| `SqlExpression.LagOver("o.total", SqlWindow.OrderBy("o.created_at"))` | `LAG(o.total, 1) OVER (ORDER BY o.created_at ASC)` |
| `SqlExpression.LeadOver("o.total", SqlWindow.OrderBy("o.created_at"), 2, 0)` | `LEAD(o.total, 2, @p0) OVER (ORDER BY o.created_at ASC)` |
| `SqlExpression.FirstValueOver("o.total", SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at"))` | `FIRST_VALUE(o.total) OVER (PARTITION BY o.user_id ORDER BY o.created_at ASC)` |
| `SqlExpression.NthValueOver("o.total", 2, SqlWindow.OrderBy("o.created_at"))` | `NTH_VALUE(o.total, 2) OVER (ORDER BY o.created_at ASC)` |
| `SqlExpression.Sum("o.total").Over(SqlWindow.OrderBy("o.created_at").Rows(WindowFrameBound.UnboundedPreceding, WindowFrameBound.CurrentRow))` | `SUM(o.total) OVER (ORDER BY o.created_at ASC ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW)` |

## Raggruppamenti e operazioni sugli insiemi

```csharp
// il totale degli ordini di ogni utente, con il totale di tutti gli utenti (ROLLUP) e solo sopra 1000
SelectQuery totalsQuery = new SelectQuery()
    .Select("o.user_id")
    .Select(SqlExpression.Sum("o.total").As("total"))
    .From("orders", "o")
    .GroupBy("o.user_id")
    .WithRollup();   // WITH ROLLUP (MySQL) / ROLLUP (...) (PostgreSQL)
totalsQuery.GetHaving().AddComparison(SqlExpression.Sum("o.total"), 1000, Operator.GreaterThan);

// PostgreSQL: più raggruppamenti in una query, e quali righe sono i totali
SelectQuery setsQuery = new SelectQuery()
    .Select("status", "user_id")
    .Select(SqlExpression.Sum("total").As("total"), SqlExpression.Grouping("status").As("is_total"))
    .From("orders")
    .GroupingSets(["status", "user_id"], ["status"], []);   // oppure WithCube()

// operazioni sugli insiemi: le righe di due query con le stesse colonne
SelectQuery paidQuery = new SelectQuery()
    .Select("id")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("status", "paid"));

SelectQuery shippedQuery = new SelectQuery()
    .Select("id")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("status", "shipped"));
paidQuery.UnionAll(shippedQuery);   // anche Union, Intersect, IntersectAll, Except, ExceptAll
```

## CTE

```csharp
// una CTE: gli ordini dal 1° novembre 2026, letti come la tabella "recent"
SelectQuery recentQuery = new SelectQuery()
    .Select("id", "total")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("created_at", new DateTime(2026, 11, 1), Operator.GreaterThanOrEqual));

SelectQuery bigQuery = new SelectQuery()
    .Select("r.id")
    .With("recent", recentQuery)
    .From("recent", "r")
    .Where(new PredicateCollection().AddComparison("r.total", 100, Operator.GreaterThan));

// una CTE ricorsiva: una categoria e tutte le categorie che stanno sotto
SelectQuery anchorQuery = new SelectQuery()
    .Select("id", "parent_id")
    .From("categories")
    .Where(new PredicateCollection().AddComparison("id", 7));

SelectQuery stepQuery = new SelectQuery()
    .Select("c.id", "c.parent_id")
    .From("categories", "c")
    .InnerJoin(("tree", "t"), "id", "c.parent_id");

SelectQuery treeQuery = new SelectQuery()
    .Select("id")
    .WithRecursive("tree", anchorQuery.UnionAll(stepQuery), "id", "parent_id")
    .From("tree");
```
