# Zenze.Providers.PostgreSql

The PostgreSQL dialect of [Zenze](https://github.com/catinaboxsoftware/zenze): it writes the queries of the query builder in the SQL of PostgreSQL, with the casts of enumerations, `jsonb` and `citext`. It depends on no driver.

**Most applications need `Zenze.Providers.PostgreSql.Npgsql`** instead, which adds the Npgsql driver and the registration, and brings this one. Add this package alone to use another ADO.NET driver, or in a library that only writes queries.

```bash
dotnet add package Zenze.Providers.PostgreSql
```

```csharp
// writes a query in the SQL of PostgreSQL, with its parameters, without a connection
SelectQuery query = new SelectQuery()
    .Select("id", "email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("country", "IT"))
    .OrderBy("id")
    .Limit(10);
(string sql, Dictionary<string, object?> parameters) = query.GetQuery(PostgreSqlDialect.Instance);
```

## More

- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
