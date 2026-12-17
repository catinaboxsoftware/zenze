# Migrazioni

[English](../en/migrations.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

Zenze.Migrations applica in ordine gli script SQL che scrivi tu ai database registrati con Zenze; dopo una modifica dello schema, `zenze scaffold` aggiorna il codice. Gli script non vengono generati dal codice: lo schema resta tuo, scritto in SQL. Aggiungi il pacchetto del tuo database:

```bash
dotnet add package Zenze.Migrations.MySql        # MySQL
dotnet add package Zenze.Migrations.MariaDb      # MariaDB, sopra quello di MySQL
dotnet add package Zenze.Migrations.PostgreSql   # PostgreSQL
dotnet add package Zenze.Migrations.Sqlite       # SQLite
dotnet add package Zenze.Migrations.SqlServer    # SQL Server
```

**Gli script.** Un file per ogni modifica, in una cartella: `1_users.sql`, `2_orders.sql`, `10_order_notes.sql`. Un file si chiama `N.sql` o `N_nome.sql`, con un nome di lettere, cifre, `.`, `-` e `_`; gli altri file vengono ignorati (anche `3_add users.sql`), due file con lo stesso numero vengono rifiutati. Il numero decide l'ordine (10 viene dopo 2): uno script nuovo con un numero più basso di uno già applicato viene eseguito comunque, dopo, quindi numera ogni script nuovo dopo l'ultimo. Uno script è SQL semplice, anche con più istruzioni, in UTF-8. Su SQL Server uno script si può dividere con righe che contengono solo `GO`, come nei suoi strumenti (una `CREATE VIEW` deve stare da sola tra due di esse); tutte le parti girano nella stessa transazione. Uno script già applicato non si cambia mai: se ne scrive uno nuovo. Lo SHA-256 è del file così com'è, fine riga compresi: tienili fissi (ad esempio con `.gitattributes`), altrimenti un checkout con altri fine riga vede ogni script come modificato.

**Cosa succede su ogni database.**
- La tabella della storia (`_zenze_migration` per default) tiene il numero, lo SHA-256 e l'ora di ogni script applicato; viene creata se manca.
- Prima di eseguire qualsiasi cosa, ogni script applicato deve essere ancora nella cartella e uguale: altrimenti le migrazioni si fermano con una `MigrationException`.
- Ogni script nuovo gira in una transazione con la sua riga della storia. Su PostgreSQL, SQLite e SQL Server uno script che fallisce viene annullato; MySQL e MariaDB fanno da soli il commit delle istruzioni DDL, quindi tieni una modifica dello schema per script.
- Un lock impedisce a due istanze di migrare insieme: un lock con nome di tutto il server su MySQL e MariaDB, un advisory lock di tutto il database su PostgreSQL (anche tra i suoi schemi), un application lock del database su SQL Server. Su MySQL e MariaDB le istanze che migrano database diversi dello stesso server si aspettano a vicenda: un `LockName` diverso le tiene separate. Su SQLite ogni script prende il database a turno, e uno script applicato nel frattempo viene saltato.

**All'avvio**, prima che l'applicazione serva le richieste: un errore ferma l'avvio, così l'applicazione non gira mai su un database non migrato.

```csharp
// Program.cs
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMySql("Shop")
    .AddZenzeOrm();
WebApplication app = builder.Build();

// gli script della cartella Migrations, applicati al database registrato senza chiave
MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UseMySql();
await app.ApplyZenzeMigrationsAsync(migrations);

app.Run();
```

Su MariaDB aggiungi `Zenze.Migrations.MariaDb` e sceglilo con `UseMariaDb()`, come registri il database con `AddZenzeMariaDb`.

**Più database e tenant.** Passa le chiavi dei database da migrare: `null` è il database registrato senza chiave. Una registrazione con `KeyedService.AnyKey` risolve una chiave quando gliela chiedi, ma non sa elencare le chiavi: è l'applicazione a elencare i suoi tenant.

```csharp
// Program.cs: il database senza chiave, "common" e i tenant elencati dall'applicazione (ad esempio letti da "common")
// TenantDirectory: il servizio che risolve una chiave nel suo server e schema (vedi I tenant scelti a runtime per chiave)
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddZenzeMySql("Shop");
builder.AddKeyedZenzeMySql(KeyedService.AnyKey, (provider, key) => provider.GetRequiredService<TenantDirectory>().GetTarget($"{key}"));
WebApplication app = builder.Build();

string[] tenants = ["tenant_foo_0042", "tenant_bar_0001"];
MigrationOptions migrations = new MigrationOptions { Directory = Path.Combine(AppContext.BaseDirectory, "Migrations") }
    .UseMySql();
IReadOnlyDictionary<string, int> applied = await app.ApplyZenzeMigrationsAsync(migrations, [null, "common", .. tenants]);   // script applicati, per database
```

Ogni database ha il suo scope, con la sessione e lo schema della sua registrazione; i database prima di un errore restano migrati.

| Opzione | Significato |
|---|---|
| `Directory` | La cartella degli script. |
| `TableName` | La tabella della storia, `_zenze_migration` per default: impostala per tenere una storia esistente. |
| `LockName` | Il nome del lock, `zenze_migration` per default. |
| `LockTimeout` | Quanto aspettare il lock tenuto da un'altra istanza, 30 secondi per default. |
| `BeforeApply` | Una funzione eseguita su ogni database prima dei suoi script, fuori dal lock. |

**Da riga di comando**, con lo stesso provider e la stessa connessione di `zenze scaffold`:

```bash
zenze migrate --provider mysql --directory Migrations   # la connessione da ZENZE_CONNECTION
```

`--schema` esegue gli script in un altro schema (il database su MySQL e MariaDB), `--table`, `--lock-name` e `--lock-timeout` impostano la tabella della storia e il lock. `--schema` viene rifiutato su SQLite e su SQL Server, che non sa cambiare lo schema di una sessione: scrivilo nei nomi degli script. Il codice di uscita è 0 in caso di successo, 1 per errori della connessione, del database, degli script o del lock, 2 per opzioni del comando sbagliate.
