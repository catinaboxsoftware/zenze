# Zenze.Providers.MySql

The MySQL dialect of [Zenze](https://github.com/catinaboxsoftware/zenze): it writes the queries of the query builder in the SQL of MySQL, with MySQL functions, index and optimizer hints, and named locks. It depends on no driver.

**Most applications need `Zenze.Providers.MySql.MySqlConnector`** instead, which adds the MySqlConnector driver and the registration, and brings this one. Add this package alone to use another ADO.NET driver, or in a library that only writes queries.

```bash
dotnet add package Zenze.Providers.MySql
```

```csharp
// writes a query in the SQL of MySQL, with its parameters, without a connection
SelectQuery query = new SelectQuery()
    .Select("id", "email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("country", "IT"))
    .OrderBy("id")
    .Limit(10);
(string sql, Dictionary<string, object?> parameters) = query.GetQuery(MySqlDialect.Instance);
```

## More

- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
