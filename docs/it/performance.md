# Prestazioni

[English](../en/performance.md) · **Italiano**

[← Zenze](../../README.it.md) · [Documentazione](README.md)

Sui server di database Zenze legge veloce quanto ADO.NET puro e Dapper, scrive un po' più lentamente perché rilegge la riga scritta, ed è veloce quanto EF Core o di più. I numeri vengono dal benchmark in [benchmarks/Zenze.Benchmarks](https://github.com/catinaboxsoftware/zenze/tree/main/benchmarks/Zenze.Benchmarks), che puoi eseguire tu stesso.

## In breve

Il tempo che impiega Zenze rispetto a **EF Core**, con un contesto nuovo per ogni operazione, come si usa di solito: −30% è il 30% in meno, +5% è il 5% in più.

| | SQLite | MySQL | MariaDB | PostgreSQL | SQL Server |
|---|---|---|---|---|---|
| Una riga per chiave | −81% | −33% | −30% | −30% | −22% |
| 100 righe | −34% | −25% | −24% | −31% | −22% |
| 10.000 righe | −12% | −22% | −27% | −25% | −12% |
| Insert | −58% | −51% | −54% | −27% | −28% |
| Update | −61% | −45% | −49% | −15% | −19% |

Rispetto a **EF Core tuned**, con contesti riutilizzati e query precompilate:

| | SQLite | MySQL | MariaDB | PostgreSQL | SQL Server |
|---|---|---|---|---|---|
| Una riga per chiave | −47% | +1% | +1% | 0% | +2% |
| 100 righe | −20% | −3% | −2% | −11% | −1% |
| 10.000 righe | −11% | −23% | −26% | −23% | −10% |
| Insert | −32% | −39% | −45% | −2% | −3% |
| Update | −36% | −49% | −41% | +3% | 0% |

Queste percentuali sono un'indicazione, non una garanzia: vengono da una sola macchina e da un'esecuzione breve, e cambiano con il server, la rete e i dati. Confronta le righe di un database, non i database tra loro: SQLite non ha rete, e SQL Server girava emulato. Alcuni valori vengono da misure che variavano di oltre il 10% e possono essere molto diversi in un'altra esecuzione: l'insert e l'update su MySQL. Le misure da cui vengono sono qui sotto, e puoi [eseguire il benchmark da te](https://github.com/catinaboxsoftware/zenze/tree/main/benchmarks/Zenze.Benchmarks).

## Cosa si misura

Ogni operazione apre la propria sessione o connessione, come una richiesta web, su una tabella di 10.000 righe (`id`, `name`, `notes`, `created_at`, `status`, `updated_at` e una colonna generata dal database):

- **Una riga per chiave**, **100 righe** (`id <= 100`, ordinate) e **10.000 righe** (tutta la tabella, ordinata).
- **Insert**, con rilettura della chiave: Zenze rilegge anche l'intera riga, con i default e la colonna generata, come fanno i suoi crudder; Dapper e ADO.NET rileggono solo la chiave.
- **Update**: legge una riga, cambia `notes` e la salva.

Cinque modi di fare lo stesso lavoro: **Zenze** (il crudder generato), **Dapper**, **ADO.NET** puro, **EF Core** (un nuovo contesto per ogni operazione, `AsNoTracking` nelle letture) ed **EF Core tuned** (`DbContext` da pool e query compilate, come lo si ottimizza in produzione).

## Ambiente

| | |
|---|---|
| Data | 29 novembre 2026 (memoria misurata di nuovo il 10 dicembre 2026); PostgreSQL e SQL Server il 17 dicembre 2026, con .NET 10.0.16, BenchmarkDotNet 0.15.8, EF Core 10.0.16, Npgsql 10.0.4 e la versione di Zenze di quel giorno |
| Macchina | Apple M5, 10 core, 32 GB di RAM, macOS 27.2.1 |
| Runtime | .NET 10.0.403, build Release, BenchmarkDotNet 0.15.2 |
| Esecuzione | job `short`, 3 lanci da 6 iterazioni di riscaldamento e 15 misurate per ogni benchmark |
| Zenze | 0.8.1 |
| Altri | Dapper 2.1.100; EF Core 10.0.15 (Npgsql 10.0.1, Microsoft.EntityFrameworkCore.Sqlite 10.0.15, Microting.EntityFrameworkCore.MySql 10.0.7); Npgsql 10.0.3; MySqlConnector 3.0.0; Microsoft.Data.Sqlite 10.0.15 |
| Database | PostgreSQL 18.7, MySQL 9.7.4 e MariaDB 12.3.4, installati con Homebrew sulla stessa macchina e raggiunti su `127.0.0.1`, con la durabilità del commit ridotta (`synchronous_commit=off`; `innodb_flush_log_at_trx_commit=2` e `sync_binlog=0`) perché il disco non nasconda il costo delle librerie; SQLite 3 su file, in modalità WAL con `synchronous=NORMAL` |

## Risultati

Ogni cella è il tempo medio di una operazione e la memoria che alloca. **Grassetto**: entro il 5% della più veloce della riga. `~`: una misura instabile (deviazione standard sopra il 10% della media), da non commentare. Confronta le librerie **dentro lo stesso database**, non i database tra loro: SQLite gira dentro il processo, senza rete, gli altri passano dal loopback.

**SQLite 3 (WAL, synchronous=NORMAL)**

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | 5,4 µs · 8,1 KB | 4,2 µs · 2,8 KB | **3,2 µs** · 1,8 KB | 10,1 µs · 8,6 KB | 28,2 µs · 65,2 KB |
| 100 righe | **66,3 µs** · 44,8 KB | 78,6 µs · 46,6 KB | ~73,5 µs · 34,0 KB | 82,4 µs · 59,4 KB | 100 µs · 118 KB |
| 10.000 righe | **7,35 ms** · 3,8 MB | 8,47 ms · 4,4 MB | **7,09 ms** · 3,3 MB | 8,25 ms · 5,1 MB | 8,37 ms · 5,2 MB |
| Insert | 18,0 µs · 12,2 KB | 16,4 µs · 2,7 KB | **15,0 µs** · 1,9 KB | 26,4 µs · 18,4 KB | 42,8 µs · 71,1 KB |
| Update | 18,9 µs · 18,9 KB | 12,4 µs · 4,2 KB | **10,8 µs** · 2,7 KB | 29,4 µs · 23,6 KB | 49,0 µs · 79,5 KB |

**MySQL 9.7.4**

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | **84,8 µs** · 14,1 KB | **83,0 µs** · 8,8 KB | **82,1 µs** · 7,0 KB | **83,9 µs** · 10,0 KB | 126 µs · 94,6 KB |
| 100 righe | **137 µs** · 38,3 KB | 140 µs · 40,3 KB | **132 µs** · 26,8 KB | 141 µs · 48,4 KB | 183 µs · 135 KB |
| 10.000 righe | **3,26 ms** · 2,6 MB | 3,92 ms · 3,2 MB | **3,34 ms** · 2,1 MB | 4,26 ms · 3,9 MB | 4,17 ms · 4,0 MB |
| Insert | 113 µs · 21,1 KB | **98,6 µs** · 6,1 KB | 107 µs · 5,9 KB | 184 µs · 24,8 KB | ~232 µs · 106 KB |
| Update | 172 µs · 27,9 KB | **151 µs** · 11,9 KB | **147 µs** · 9,8 KB | ~337 µs · 31,4 KB | 313 µs · 115 KB |

**MariaDB 12.3.4**

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | **79,7 µs** · 14,1 KB | **80,1 µs** · 8,8 KB | **76,8 µs** · 6,9 KB | **79,2 µs** · 10,0 KB | 114 µs · 91,2 KB |
| 100 righe | 128 µs · 38,3 KB | 125 µs · 40,3 KB | **119 µs** · 26,8 KB | 130 µs · 48,5 KB | 169 µs · 132 KB |
| 10.000 righe | **2,93 ms** · 2,6 MB | 3,70 ms · 3,2 MB | **2,86 ms** · 2,1 MB | 3,97 ms · 3,9 MB | 4,01 ms · 4,0 MB |
| Insert | **85,3 µs** · 18,6 KB | **82,0 µs** · 6,1 KB | **81,8 µs** · 5,9 KB | 154 µs · 20,9 KB | 186 µs · 98,7 KB |
| Update | 131 µs · 27,9 KB | **117 µs** · 11,9 KB | **115 µs** · 9,8 KB | 221 µs · 31,2 KB | 259 µs · 112 KB |

**PostgreSQL 18.7**

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | 52,4 µs · 9,2 KB | **48,7 µs** · 3,5 KB | **47,5 µs** · 2,5 KB | 52,5 µs · 4,8 KB | 74,4 µs · 58,1 KB |
| 100 righe | **79,2 µs** · 33,5 KB | **77,6 µs** · 35,0 KB | **76,2 µs** · 22,6 KB | 89,0 µs · 43,0 KB | 115 µs · 98,5 KB |
| 10.000 righe | **2,63 ms** · 2,6 MB | 3,17 ms · 3,2 MB | **2,61 ms** · 2,1 MB | 3,42 ms · 3,9 MB | 3,49 ms · 4,0 MB |
| Insert | 57,0 µs · 13,4 KB | 54,9 µs · 3,3 KB | **51,2 µs** · 2,7 KB | 58,2 µs · 15,1 KB | 78,5 µs · 65,0 KB |
| Update | 103 µs · 20,5 KB | **86,3 µs** · 5,2 KB | **84,7 µs** · 4,2 KB | 100 µs · 16,1 KB | 121 µs · 68,8 KB |

### SQL Server, rispetto a EF Core

Su SQL Server la tabella riporta solo il tempo e la memoria di ogni libreria **rispetto a EF Core** (−25%: un quarto in meno, +10%: un decimo in più; prima il tempo, poi la memoria), perché il confronto è tra le librerie, sullo stesso server: non dice nulla su quanto è veloce il database. I tempi assoluti, che dipendono anche dal server, non ci sono perché la licenza di SQL Server limita la pubblicazione dei suoi benchmark: per averli, esegui il benchmark sul tuo server. Le operazioni, la tabella e l'esecuzione sono le stesse di sopra.

| | Zenze | Dapper | ADO.NET | EF Core tuned | EF Core |
|---|---|---|---|---|---|
| Una riga per chiave | **−22%** · −85% | **−22%** · −91% | **−22%** · −93% | **−23%** · −90% | riferimento |
| 100 righe | **−22%** · −72% | **−22%** · −71% | **−24%** · −80% | **−21%** · −64% | riferimento |
| 10.000 righe | **−12%** · −30% | **−8%** · −35% | **−12%** · −39% | −3% · −2% | riferimento |
| Insert | −28% · −81% | **−32%** · −93% | **−32%** · −93% | −26% · −80% | riferimento |
| Update | −19% · −72% | **−24%** · −88% | **−25%** · −90% | −19% · −77% | riferimento |

Misurato in due esecuzioni il 17 dicembre 2026 sulla stessa macchina, con .NET 10.0.16, BenchmarkDotNet 0.15.8, Dapper 2.1.100, EF Core 10.0.16, Microsoft.Data.SqlClient 7.1.2 e il container di SQL Server 2025, che su questa macchina gira emulato. Un server emulato è più lento, quindi il tempo speso nelle librerie pesa meno: su uno nativo aspettati differenze più grandi.

Zenze è alla pari con Dapper e ADO.NET nelle letture e impiega il 6–8% in più nelle scritture, perché rilegge la riga. Rispetto a EF Core impiega dal 12 al 28% di tempo in meno; rispetto a EF Core tuned è alla pari su una riga, su 100 righe e negli update, e impiega il 10% in meno su 10.000 righe.

### Quanto costa il query builder

Creare una query e scriverne l'SQL e i parametri, senza database: una select con una join, due condizioni, un ordine e un limite; un insert di tre valori che restituisce la chiave (su MySQL senza); un update di una colonna per chiave.

| | MySQL | PostgreSQL | SQLite | SQL Server |
|---|---|---|---|---|
| Select | 0,59 µs · 3,6 KB | 0,56 µs · 3,5 KB | 0,58 µs · 3,6 KB | 0,61 µs · 3,8 KB |
| Insert | 1,11 µs · 5,9 KB | 1,16 µs · 6,3 KB | 1,17 µs · 6,3 KB | 1,22 µs · 6,7 KB |
| Update | 0,23 µs · 1,8 KB | 0,23 µs · 1,8 KB | 0,23 µs · 1,8 KB | 0,29 µs · 2,1 KB |

## Come leggerli

- **Letture:** Zenze è alla pari con Dapper e ADO.NET sui server (un po' più lento in due casi: una riga su PostgreSQL, l'8–10% in più, e 100 righe su MariaDB, fino all'8% in più) e davanti a EF Core in ogni lettura, fino al 19% del suo tempo su una riga di SQLite. Rispetto a EF Core tuned le letture di una riga e di 100 righe sono alla pari, tranne le 100 righe su PostgreSQL, dove Zenze impiega l'11% in meno, ed entrambe su SQLite, dove impiega dal 20 al 50% in meno, e Zenze impiega dal 10 al 26% in meno su 10.000 righe.
- **Scritture:** Zenze impiega dal 4% al 22% in più di Dapper e ADO.NET sui server, tralasciando le celle instabili (di più su SQLite, dove un'intera operazione dura 10–20 µs), perché rilegge la riga per darti chiavi, default e colonne generate, cosa che loro non fanno. Rispetto a EF Core tuned impiega dal 30 al 50% in meno su MySQL, MariaDB e SQLite, e circa lo stesso su PostgreSQL.
- **Memoria:** Zenze alloca da 1,6 a 4,5 volte quello che alloca Dapper su righe singole e scritture, tra 0,7 e 1,9 volte quello che alloca EF Core tuned, e una frazione (0,1–0,7) di quello che alloca EF Core con un nuovo contesto per ogni operazione.
- **Cosa questi numeri non dicono:** una macchina, un solo carico (operazioni in sequenza, un thread), niente join, niente righe larghe, niente rete tra host, una run breve. Prendili come un'indicazione, i rapporti più che i microsecondi, e misura il tuo carico.

Per eseguirlo servono l'SDK .NET e, per i server, Docker (il benchmark avvia `mysql:9.7`, `postgres:18`, `mariadb:12.3` e SQL Server 2025 con Testcontainers; su un Mac con Apple silicon SQL Server richiede Rosetta in Docker Desktop) oppure i tuoi server, di cui passi le stringhe di connessione in `ZENZE_BENCH_MYSQL`, `ZENZE_BENCH_MARIADB`, `ZENZE_BENCH_POSTGRESQL` e `ZENZE_BENCH_SQLSERVER`:

```bash
# esegue i benchmark di ogni database (SQLite non richiede altro), con il report in BenchmarkDotNet.Artifacts
dotnet run -c Release --project benchmarks/Zenze.Benchmarks -- --filter '*' --job short --launchCount 3 --warmupCount 6 --iterationCount 15
```
