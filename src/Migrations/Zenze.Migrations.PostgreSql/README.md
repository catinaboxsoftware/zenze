# Zenze.Migrations.PostgreSql

Applies your SQL scripts to a PostgreSQL database, in order and once each, at startup or from the command line. The scripts are yours: they are not generated from the code. It brings `Zenze.Migrations`.

```bash
dotnet add package Zenze.Migrations.PostgreSql
```

```csharp
// Program.cs: applies the scripts of the Migrations folder before serving requests
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzePostgreSql("Shop");
WebApplication app = builder.Build();

MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UsePostgreSql();
await app.ApplyZenzeMigrationsAsync(migrations);

app.Run();
```

The registration of the database, `AddZenzePostgreSql`, is in `Zenze.Providers.PostgreSql.Npgsql`.

A script that fails is undone, its changes of the schema included.

## More

- [Migrations](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/migrations.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
