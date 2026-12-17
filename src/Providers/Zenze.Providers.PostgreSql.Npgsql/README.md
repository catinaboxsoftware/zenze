# Zenze.Providers.PostgreSql.Npgsql

[Zenze](https://github.com/catinaboxsoftware/zenze) on PostgreSQL, with the Npgsql driver. **This is the package most applications need**: it brings the driver, the PostgreSQL dialect and the query builder, and registers them.

```bash
dotnet add package Zenze.Providers.PostgreSql.Npgsql
```

```csharp
// Program.cs: a QuerySession for each request, on the database of the connection string "Shop"
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzePostgreSql("Shop");
```

For typed entities and CRUD generated from your schema add `Zenze.Orm`, and chain `.AddZenzeOrm()`.

## Which package

| You want | Package |
|---|---|
| PostgreSQL with Npgsql | this one |
| PostgreSQL with another ADO.NET driver | `Zenze.Providers.PostgreSql` |

## More

- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
