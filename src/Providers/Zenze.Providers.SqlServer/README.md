# Zenze.Providers.SqlServer

The SQL Server dialect of [Zenze](https://github.com/catinaboxsoftware/zenze): it writes the queries of the query builder in the SQL of SQL Server, with `OUTPUT`, `MERGE`, typed parameters, table hints and `STRING_AGG`. It depends on no driver.

**Most applications need `Zenze.Providers.SqlServer.MicrosoftDataSqlClient`** instead, which adds the Microsoft.Data.SqlClient driver and the registration, and brings this one. Add this package alone to use another ADO.NET driver, or in a library that only writes queries.

```bash
dotnet add package Zenze.Providers.SqlServer
```

```csharp
// writes a query in the SQL of SQL Server, with its parameters, without a connection
SelectQuery query = new SelectQuery()
    .Select("id", "email")
    .From("users")
    .Where(new PredicateCollection().AddComparison("country", "IT"))
    .OrderBy("id")
    .Limit(10);
(string sql, Dictionary<string, object?> parameters) = query.GetQuery(SqlServerDialect.Instance);
```

## More

- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
