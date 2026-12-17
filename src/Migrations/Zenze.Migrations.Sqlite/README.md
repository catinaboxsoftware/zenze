# Zenze.Migrations.Sqlite

Applies your SQL scripts to a SQLite database, in order and once each, at startup or from the command line. The scripts are yours: they are not generated from the code. It brings `Zenze.Migrations`.

```bash
dotnet add package Zenze.Migrations.Sqlite
```

```csharp
// Program.cs: applies the scripts of the Migrations folder before serving requests
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeSqlite("Shop");
WebApplication app = builder.Build();

MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UseSqlite();
await app.ApplyZenzeMigrationsAsync(migrations);

app.Run();
```

The registration of the database, `AddZenzeSqlite`, is in `Zenze.Providers.Sqlite.MicrosoftDataSqlite`.

A script that fails is undone, its changes of the schema included.

## More

- [Migrations](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/migrations.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
