# Zenze.Providers.SqlServer.MicrosoftDataSqlClient

[Zenze](https://github.com/catinaboxsoftware/zenze) on SQL Server, with the Microsoft.Data.SqlClient driver. **This is the package most applications need**: it brings the driver, the SQL Server dialect and the query builder, and registers them.

```bash
dotnet add package Zenze.Providers.SqlServer.MicrosoftDataSqlClient
```

```csharp
// Program.cs: a QuerySession for each request, on the database of the connection string "Shop"
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeSqlServer("Shop");
```

For typed entities and CRUD generated from your schema add `Zenze.Orm`, and chain `.AddZenzeOrm()`.

## Which package

| You want | Package |
|---|---|
| SQL Server with Microsoft.Data.SqlClient | this one |
| SQL Server with another ADO.NET driver | `Zenze.Providers.SqlServer` |

## More

- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
