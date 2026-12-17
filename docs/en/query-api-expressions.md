# The query API: expressions, windows, grouping and CTE

**English** · [Italiano](../it/query-api-expressions.md)

[← Zenze](../../README.md) · [Documentation](README.md)

## Expressions and functions

Expressions go wherever a column goes: in `Select` (with `As` for the alias), `Where`, `GroupBy`, `OrderBy`, `Set`. Their arguments can be column names, mapped columns or other expressions; values become parameters. In arithmetic (`Add`, `Subtract`, `Multiply`, `Divide`) a string is a column name and a number is a parameter, so `Add("o.total", "o.paid")` adds two columns and `Add("o.total", 10)` adds a parameter; a value of another type does not compile.

```csharp
OrderTableMap o = new("o");

// the total of the orders of each user, rounded
SelectQuery query = Query
    .Select(o.UserId, SqlExpression.Round(SqlExpression.Sum(o.Total), 2).As("total"))
    .From(o)
    .GroupBy(o.UserId);
```

| Code | SQL (MySQL) |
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
| `SqlExpression.Year("o.created_at")`, `Month`, `Day`, `Hour`, `Minute`, `Second` | `YEAR(o.created_at)` in MySQL and MariaDB, `CAST(EXTRACT(YEAR FROM o.created_at) AS integer)` in PostgreSQL, `CAST(strftime('%Y', o.created_at) AS INTEGER)` in SQLite, `YEAR(o.created_at)` and `DATEPART(hour, ...)` in SQL Server |
| `SqlExpression.Cast("o.id", SqlDataType.Text)` | `CAST(o.id AS CHAR)` in MySQL and MariaDB, `CAST(o.id AS text)` in PostgreSQL, `CAST(o.id AS TEXT)` in SQLite, `CAST(o.id AS nvarchar(max))` in SQL Server |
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
| `SqlExpression.Int(3)` | `3`, an integer written as a literal: no parameter, e.g. for a long `IN` list or the anchor of a recursive CTE |
| `SqlExpression.Raw("NOW()")` | `NOW()` |
| `SqlExpression.Subquery(query)` | `(SELECT ...)`, a select query as a value |

The parts of a date return an integer on every database. `SqlDataType` (`Text`, `Integer`, `Decimal`, `Date`, `DateTime`) casts to a type every database has, written with its own name: `CHAR`, `SIGNED`, `DECIMAL(65, 30)`, `DATE` and `DATETIME` in MySQL and MariaDB; `text`, `bigint`, `numeric`, `date` and `timestamp` in PostgreSQL; `TEXT`, `INTEGER` and `NUMERIC` in SQLite, which writes dates and timestamps with `date(x)` and `datetime(x)`; `nvarchar(max)`, `bigint`, `decimal(38, 10)`, `date` and `datetime2` in SQL Server. The cast with a type name written by hand, `Cast("o.total", "DECIMAL(10, 2)")`, stays for the types a database alone has.

A subquery in SELECT or WHERE can refer to the alias of the outer query by naming its columns with it (`AddRelation("r.task_id", "t.task_id")` inside a subquery of a query on `task AS t`).

The arguments of functions, operations, `CASE` and windows are expressions: a column, a function, a value, an operation. A select query is one of them only through `SqlExpression.Subquery(query)`, which writes it in parentheses: `SqlExpression.Func("COALESCE", SqlExpression.Subquery(latestQuery), SqlExpression.Value(0))`. The query must return one column, and at most one row where the database requires it.

The dialect writes each function in its own syntax (e.g. `CONCAT(a, b)` on MySQL is `(a || b)` on PostgreSQL); nested arithmetic gets its parentheses. The database packages add their own functions, as static members: `SqlExpression.JsonExtract("data", "$.city")`, `SqlExpression.GroupConcat("name", distinct: true).OrderBy("name").Separator(", ")`, `SqlExpression.DateFormat(...)` (MySQL, MariaDB).

## Window functions

A window function is an expression with `Over` and a window built with `SqlWindow`; the functions that exist only with a window are named `...Over`.

```csharp
OrderTableMap o = new("o");

// each order with its position among the orders of its user, from the newest
SelectQuery query = Query
    .Select(o.Id, SqlExpression.RowNumberOver(SqlWindow.PartitionBy("o.user_id").OrderBy("o.created_at", SortDirection.Descending)).As("position"))
    .From(o);
```

| Code | SQL (MySQL) |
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

## Grouping and set operations

```csharp
// the total of the orders of each user, with the total of all users (ROLLUP) and only above 1000
SelectQuery totalsQuery = new SelectQuery()
    .Select("o.user_id")
    .Select(SqlExpression.Sum("o.total").As("total"))
    .From("orders", "o")
    .GroupBy("o.user_id")
    .WithRollup();   // WITH ROLLUP (MySQL) / ROLLUP (...) (PostgreSQL)
totalsQuery.GetHaving().AddComparison(SqlExpression.Sum("o.total"), 1000, Operator.GreaterThan);

// PostgreSQL: more groupings in one query, and which rows are the totals
SelectQuery setsQuery = new SelectQuery()
    .Select("status", "user_id")
    .Select(SqlExpression.Sum("total").As("total"), SqlExpression.Grouping("status").As("is_total"))
    .From("orders")
    .GroupingSets(["status", "user_id"], ["status"], []);   // or WithCube()

// set operations: the rows of two queries with the same columns
SelectQuery paidQuery = new SelectQuery()
    .Select("id")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("status", "paid"));

SelectQuery shippedQuery = new SelectQuery()
    .Select("id")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("status", "shipped"));
paidQuery.UnionAll(shippedQuery);   // also Union, Intersect, IntersectAll, Except, ExceptAll
```

## CTE

```csharp
// a CTE: the orders since 1 November 2026, read as the table "recent"
SelectQuery recentQuery = new SelectQuery()
    .Select("id", "total")
    .From("orders")
    .Where(new PredicateCollection().AddComparison("created_at", new DateTime(2026, 11, 1), Operator.GreaterThanOrEqual));

SelectQuery bigQuery = new SelectQuery()
    .Select("r.id")
    .With("recent", recentQuery)
    .From("recent", "r")
    .Where(new PredicateCollection().AddComparison("r.total", 100, Operator.GreaterThan));

// a recursive CTE: a category and all the categories below it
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
