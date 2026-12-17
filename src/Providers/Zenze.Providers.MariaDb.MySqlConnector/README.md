# Zenze.Providers.MariaDb.MySqlConnector

[Zenze](https://github.com/catinaboxsoftware/zenze) on MariaDB, with the MySqlConnector driver. **This is the package most applications need**: it brings the driver, the MariaDB dialect and the query builder, and registers them.

```bash
dotnet add package Zenze.Providers.MariaDb.MySqlConnector
```

```csharp
// Program.cs: a QuerySession for each request, on the database of the connection string "Shop"
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMariaDb("Shop");
```

For typed entities and CRUD generated from your schema add `Zenze.Orm`, and chain `.AddZenzeOrm()`.

## Which package

| You want | Package |
|---|---|
| MariaDB with MySqlConnector | this one |
| MariaDB with another ADO.NET driver | `Zenze.Providers.MariaDb` |

## More

- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
