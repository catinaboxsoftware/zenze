# The query API: SELECT, conditions and joins

**English** · [Italiano](../it/query-api-select.md)

[← Zenze](../../README.md) · [Documentation](README.md)

## SELECT

```csharp
// the ways to write the columns of a SELECT, on orders joined to their users
OrderTableMap o = new("o");
UserTableMap u = new("u");

SelectQuery query = new SelectQuery()
    .Select(o.Id, o.Total.As("amount"))                 // mapped columns, with an alias where needed
    .Select("o.code")                                   // columns by name
    .Select(("o.created_at", "created"))                // columns by name, with an alias
    .Select(SqlExpression.Upper("u.name").As("name"))   // expressions
    .SelectAllColumns(u)                                // u.*
    .SelectRaw("NOW() AS now")                          // raw text, written as it is
    .Select(SqlExpression.Value(42).As("answer"))       // a parameter as a column
    .From(o)
    .InnerJoin(u, u.Id, o.UserId)
    .Distinct()
    .OrderBy("o.created_at", SortDirection.Descending)
    .Limit(20)
    .Offset(40);
```

`SelectCount()` adds `COUNT(*)` to the columns. `Clone()` copies a query; `CreateCountQuery()` turns it into its count (`SELECT COUNT(*) FROM ...`, or over a derived table when DISTINCT, GROUP BY or UNION change the rows).

## Conditions

A condition is a `PredicateCollection`: one or more conditions joined by `AND` and `OR`, which Zenze writes with their parameters. The same object goes wherever SQL takes a condition:

| Where | Code |
|---|---|
| `WHERE` of SELECT, UPDATE, DELETE | `query.Where(condition)`, `Where(w => w.Add...(...))` |
| `HAVING` | `query.Having(condition)`, `Having(h => h.Add...(...))` |
| `ON` of a join | `query.InnerJoin(u, condition)`, and the other joins |
| `CASE WHEN` | `SqlExpression.Case().When(condition, result)`, `SqlExpression.If(condition, whenTrue, whenFalse)` |
| Crudders | `SelectWhereAsync(condition)`, `CountWhereAsync(condition)`, `DeleteWhereAsync(condition)`... |

### Creating a condition

A condition is created in one of two ways, which build the same object:

- **From a column.** A mapped column (`o.Status`) or an expression (`SqlExpression.Lower("u.email")`) has a method for each SQL operator, which returns a new condition: `o.Status.EqualTo("paid")`. Every call returns a new collection: to join two conditions, add one to the other (`a.AddAnd(b)`, which changes `a`) or add both to a parent collection (`new PredicateCollection().Add(a).AddAnd(b)`, which leaves `a` and `b` as they are). This is the form for the conditions you know when you write the code. On a column of a generated map the value must have the type of the column, so `o.Total.GreaterThan("abc")` does not compile, and an enumeration is written as its text: `u.Status.EqualTo(UserEnums.Status.Active)`, also in `SqlExpression.Case(u.Status).When(...)`. A nullable column is compared with values and columns of its type without nullability (an `int?` foreign key with an `int` key, an `int[]` in `In`). A column by name or an expression without a type (`SqlExpression.Column("o.total")`, a function, `SqlExpression.Value(x)`) accepts any value, without the type check and the conversion; `.As<T>()` gives an expression a type, e.g. `SqlExpression.Sum(o.Total).As<decimal>().GreaterThan(1000m)`.
- **From an empty collection.** `new PredicateCollection()` is empty; each `Add...` method adds one condition to it, joined to the previous one with `AND`, or with `OR` in its `...Or` variant, and returns the same collection, so the calls can be chained. The column can be a name (`"o.status"`) or a map (`o.Status`). This is the form for the conditions built step by step, such as the filters of a request, and for what has no column method: a comparison between two columns (`AddRelation`), `EXISTS`, raw SQL.

```csharp
OrderTableMap o = new("o");

// the same condition in the two forms: o.status = @p0 AND o.total > @p1
PredicateCollection fromColumns = o.Status.EqualTo("paid").AddAnd(o.Total.GreaterThan(100));

PredicateCollection fromCollection = new PredicateCollection()
    .AddComparison(o.Status, "paid")
    .AddComparison(o.Total, 100, Operator.GreaterThan);

// either goes in the WHERE of a query
SelectQuery paidQuery = Query
    .Select(o.Id)
    .From(o)
    .Where(fromColumns);
```

### The conditions of a column

| Code | SQL (MySQL) |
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

### The methods of a collection

| Code | SQL (MySQL) |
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
| `AddNested(condition)` | `(...)`, see below |

Every method that takes a column takes it as a name or as a map; with a column of a generated map the value must have its type, as in the column form. `AddRelation` compares two columns without checking their types; `a.EqualTo(b)` and the joins on two typed columns check that they have the same type (or the same type with and without nullability). Every method has an `...Or` variant, joined to the previous condition with `OR`, and an `...And` variant, the same as the method; `AddNotLike`, `AddNotBetween`, `AddIsNotNull` and `AddNotExists` complete the list. With `LikePattern.Escape` and an escape character, the `%`, `_` and `[` (a wildcard on SQL Server) of a text searched by the user are matched as text, not as wildcards.

The operator of `AddComparison` is a value of the `Operator` enum, `Equals` when omitted (`AddRelation`, which compares two columns, takes the comparison operators and `Like`/`NotLike`, and refuses the others); each one has its method in the column form:

| `Operator` | SQL (MySQL) | Column form | Value |
|---|---|---|---|
| `Equals` | `o.total = @p0` | `EqualTo` | a value: with `null` the condition is never true, use `IsNull` |
| `NotEquals` | `o.total <> @p0` | `NotEqualTo` | a value |
| `GreaterThan` | `o.total > @p0` | `GreaterThan` | a value |
| `GreaterThanOrEqual` | `o.total >= @p0` | `GreaterThanOrEqualTo` | a value |
| `LessThan` | `o.total < @p0` | `LessThan` | a value |
| `LessThanOrEqual` | `o.total <= @p0` | `LessThanOrEqualTo` | a value |
| `Like` | `o.code LIKE @p0` | `Like` | a pattern, with `%` and `_` |
| `NotLike` | `o.code NOT LIKE @p0` | `NotLike` | a pattern |
| `In` | `o.id IN (@p0, @p1, @p2)` | `In` | a list (one parameter for each item; an empty list gives `1 = 0`, never true), a query, or a single value |
| `NotIn` | `o.id NOT IN (@p0, @p1, @p2)` | `NotIn` | as `In`; an empty list gives `1 = 1`, always true, and a `NULL` in the list makes it never true |
| `IsNull` | `o.deleted_at IS NULL` | `IsNull` | none: the value is ignored |
| `IsNotNull` | `o.deleted_at IS NOT NULL` | `IsNotNull` | none: the value is ignored |

### AND, OR and parentheses

The `Add...` methods write the conditions in order, without parentheses, and SQL evaluates `AND` before `OR`. To group conditions, add a collection with `Add`, `AddAnd` or `AddOr`: it goes in parentheses when it has more than one condition, and a single condition is added as it is. `AddNested`, `AddNestedAnd` and `AddNestedOr` do the same, but always in parentheses. To join two collections, add them to a parent collection, as the table shows: `new PredicateCollection().Add(a).AddAnd(b)`.

In the table `a`, `b`, `c` and `d` are four conditions: `a` is `o.status = @p0`, `b` is `o.total > @p1`, `c` is `u.country = @p2`, `d` is `o.deleted_at IS NULL`.

| SQL | From columns | From a collection |
|---|---|---|
| `a AND b` | `a.AddAnd(b)` | `.AddComparison("o.status", "paid").AddComparison("o.total", 100, Operator.GreaterThan)` |
| `a OR b` | `a.AddOr(b)` | `.AddComparison("o.status", "paid").AddComparisonOr("o.total", 100, Operator.GreaterThan)` |
| `a AND b AND c` | `a.AddAnd(b).AddAnd(c)` | three `Add...` in a row |
| `(a OR b) AND c` | `new PredicateCollection().Add(a.AddOr(b)).AddAnd(c)` | `.AddNested(a.AddOr(b)).AddComparison("u.country", "IT")` |
| `a AND (b OR c)` | `a.AddAnd(b.AddOr(c))` | `.AddComparison("o.status", "paid").AddNested(b.AddOr(c))` |
| `(a AND b) OR (c AND d)` | `new PredicateCollection().Add(a.AddAnd(b)).AddOr(c.AddAnd(d))` | `.AddNested(a.AddAnd(b)).AddNestedOr(c.AddAnd(d))` |
| `a OR b AND c`, that is `a OR (b AND c)` | `a.AddOr(b.AddAnd(c))` | `.AddComparison("o.status", "paid").AddComparisonOr("o.total", 100, Operator.GreaterThan).AddComparison("u.country", "IT")` |

The last row is the one to watch: `Add...` methods that mix `AND` and `OR` without `AddNested` give the precedence of SQL, not the order of the calls.

### Adding conditions to a query

A query starts with an empty condition for its `WHERE` and one for its `HAVING`: `GetWhere()` and `GetHaving()` return them, to add conditions with the `Add...` methods. `Where(condition)` and `Having(condition)` set the condition of the query: a second call replaces the first, and an empty condition (`Where(new PredicateCollection())`) removes it. To join conditions, build the one you want and pass it once: `.Where(new PredicateCollection().Add(a).AddAnd(b))`. The query keeps the collection you pass, not a copy: after `Where(condition)`, `GetWhere()` returns that same object, so adding to it changes `condition`. `Where(w => ...)` and `Having(h => ...)` set the condition without leaving the chain: the function receives the current condition and returns the one to use, e.g. `.Where(w => w.AddComparison("o.status", "paid").AddIsNull("o.deleted_at"))`. An empty condition writes no `WHERE`. The conditions are read when the query is built, so those added later to the condition of the query (the one passed or the one of `GetWhere()`) are written too.

```csharp
// the filters of a request, added only when given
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

## Joins

A join takes the table, by map or by name with its alias, and the condition: two columns, or a condition collection for anything else.

Two typed columns, such as those of the generated maps, must have the same .NET type, also when one of them is nullable: `InnerJoin(u, u.Id, o.UserId)` compiles with an `int` key and an `int?` foreign key, `InnerJoin(u, u.Email, o.UserId)` does not, and neither does an `int` with a `long` or two different enumerations. A column by name or an expression without a type joins any column. To compare columns of different types on purpose, pass the condition: `InnerJoin(u, new PredicateCollection().AddRelation(u.Id, o.UserId))`. A column held in a variable of type `ColumnMapBase`, without its .NET type, joins a column by name or an expression without a type, and `AddRelation` for the rest.

```csharp
OrderTableMap o = new("o");
UserTableMap u = new("u");

// the orders with their customer and, if any, their payments
SelectQuery query = Query
    .Select(o.Id, u.Email)
    .From(o)
    .InnerJoin(u, u.Id, o.UserId)
    .LeftJoin(("payments", "p"), "order_id", "o.id");
```

| Code | SQL (MySQL) |
|---|---|
| `InnerJoin(u, u.Id, o.UserId)` | `INNER JOIN users AS u ON u.id = o.user_id` |
| `InnerJoin(("users", "u"), "id", "o.user_id")` | `INNER JOIN users AS u ON u.id = o.user_id` |
| `LeftJoin(("payments", "p"), "order_id", "o.id")` | `LEFT JOIN payments AS p ON p.order_id = o.id` |
| `RightJoin(("payments", "p"), "order_id", "o.id")` | `RIGHT JOIN payments AS p ON p.order_id = o.id` |
| `Join(JoinType.Left, ("payments", "p"), new PredicateCollection().AddRelation("p.order_id", "o.id").AddComparison("p.amount", 0, Operator.GreaterThan))` | `LEFT JOIN payments AS p ON p.order_id = o.id AND p.amount > @p0` |
| `CrossJoin(("calendar", "d"))` | `CROSS JOIN calendar AS d` |
| `InnerJoin((totalsQuery, "t"), "user_id", "o.user_id")` | `INNER JOIN (SELECT user_id FROM orders) AS t ON t.user_id = o.user_id` |
| `InnerJoin(("users", "u"), "id", "o.user_id").AddTableHint("u", IndexHint.Force("idx_users").ForJoin())` | `INNER JOIN users AS u FORCE INDEX FOR JOIN (idx_users) ON u.id = o.user_id` |

`FullJoin` writes `FULL JOIN` on PostgreSQL, SQLite and SQL Server (MySQL and MariaDB do not have it). `totalsQuery` is any `SelectQuery`, used as a derived table. Index hints (`IndexHint.Use`, `Force`, `Ignore` of `Zenze.Providers.MySql.Indexes`) are added to a table of the query, in `From` or in a join, with `AddTableHint("o", IndexHint.Force("idx_users"))` (by alias, name or map); they exist on MySQL and MariaDB only, while SQL Server has its own (`TableHint` of `Zenze.Providers.SqlServer`).
