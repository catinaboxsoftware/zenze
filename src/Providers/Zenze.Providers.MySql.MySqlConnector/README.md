# Zenze.Providers.MySql.MySqlConnector

[Zenze](https://github.com/catinaboxsoftware/zenze) on MySQL, with the MySqlConnector driver. **This is the package most applications need**: it brings the driver, the MySQL dialect and the query builder, and registers them.

```bash
dotnet add package Zenze.Providers.MySql.MySqlConnector
```

```csharp
// Program.cs: a QuerySession for each request, on the database of the connection string "Shop"
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMySql("Shop");
```

For typed entities and CRUD generated from your schema add `Zenze.Orm`, and chain `.AddZenzeOrm()`.

## Which package

| You want | Package |
|---|---|
| MySQL with MySqlConnector | this one |
| MySQL with another ADO.NET driver | `Zenze.Providers.MySql` |

## More

- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
