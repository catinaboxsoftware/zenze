# Zenze.Migrations.MariaDb

Applies your SQL scripts to a MariaDB database, in order and once each, at startup or from the command line. The scripts are yours: they are not generated from the code. It brings `Zenze.Migrations`.

```bash
dotnet add package Zenze.Migrations.MariaDb
```

```csharp
// Program.cs: applies the scripts of the Migrations folder before serving requests
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMariaDb("Shop");
WebApplication app = builder.Build();

MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UseMariaDb();
await app.ApplyZenzeMigrationsAsync(migrations);

app.Run();
```

The registration of the database, `AddZenzeMariaDb`, is in `Zenze.Providers.MariaDb.MySqlConnector`.

MariaDB commits the DDL statements by itself: keep one change of the schema for each script.

## More

- [Migrations](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/migrations.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
