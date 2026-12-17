# Zenze.Providers.Sqlite.MicrosoftDataSqlite

[Zenze](https://github.com/catinaboxsoftware/zenze) on SQLite, with the Microsoft.Data.Sqlite driver. **This is the package most applications need**: it brings the driver, the SQLite dialect and the query builder, and registers them.

```bash
dotnet add package Zenze.Providers.Sqlite.MicrosoftDataSqlite
```

```csharp
// Program.cs: a QuerySession for each request, on the database of the connection string "Shop"
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeSqlite("Shop");
```

For typed entities and CRUD generated from your schema add `Zenze.Orm`, and chain `.AddZenzeOrm()`.

## Which package

| You want | Package |
|---|---|
| SQLite with Microsoft.Data.Sqlite | this one |
| SQLite with another ADO.NET driver | `Zenze.Providers.Sqlite` |

## More

- [Databases and dialects](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/databases-and-dialects.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
