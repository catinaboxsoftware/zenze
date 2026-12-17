# Zenze, EF Core and Dapper

**English** · [Italiano](../it/comparison.md)

[← Zenze](../../README.md) · [Documentation](README.md)

An honest comparison: what each one does best and what Zenze does not do. The performance figures are in [Performance](performance.md#performance), measured by a benchmark that is part of this repository.

| | EF Core | Dapper | Zenze |
|---|---|---|---|
| Approach | ORM: code first or database first, LINQ | SQL written by hand, rows mapped to objects | database first: SQL-shaped query builder and CRUD generated from the schema |
| How you write a query | LINQ, translated to SQL by EF | SQL text | fluent methods with the names of the SQL clauses, or SQL text |
| The SQL that runs | written by EF: sometimes complex (split queries, correlated subqueries) | exactly yours | yours, through the builder; the queries of the crudders are tagged with the method that ran them |
| Table and column names checked by the compiler | yes, from the model | no, they are strings | yes, from the generated maps (strings still allowed) |
| Rows to objects | automatic: entities and projections | automatic by column name, with code generated at runtime | generated entities; DTOs and records by column name, or read with a function you write |
| Change tracking | the whole graph, in the context | none | each entity tracks its changed columns; no graph, no context |
| Relationships | navigations, `Include`, lazy loading | multi-mapping by hand | generated methods to read related rows through foreign keys; explicit joins |
| Insert reading back key and defaults | yes | by hand | yes, also generated and `ON UPDATE` columns |
| Many rows | `AddRange` and `SaveChanges`, batched | `Execute` with a list: one command per row, not batched | `InsertManyAsync` (batched, keys read back) and `BulkInsertAsync` (multi-row `INSERT`) |
| Database features | through the provider, partly | anything, as raw SQL | in the dialect: upsert, `RETURNING`, window functions, `GROUPING SETS`, locks, optimizer hints, MySQL named locks |
| Schemas and tenants | schema in the model, connection per context | by hand | schema of each table chosen at runtime, keyed and per-scope registrations, one pool per server |
| Hooks | many interceptors | none | `ICrudderHook` after each entity write, `AfterCommitAsync` |
| Migrations | yes, generated from the model | no | SQL scripts written by you, applied with `Zenze.Migrations` (optional): the schema is the source of truth, not a model |
| Databases | many providers (SQL Server, PostgreSQL, MySQL, SQLite, Oracle, Cosmos DB...) | any ADO.NET driver | MySQL, MariaDB, PostgreSQL, SQLite, SQL Server; `Zenze.Ado` works with any ADO.NET driver |
| Tests | in-memory and SQLite providers | real database | real database (a SQLite file only for an application on SQLite) |
| Speed | baseline | close to plain ADO.NET | reads like Dapper; writes 4–20% slower than Dapper on database servers (they read the row back); up to 50% less time than EF Core tuned on MySQL, MariaDB and SQLite writes; see [Performance](performance.md#performance) |
| Maturity and ecosystem | very mature, large ecosystem, tools and documentation | very mature, very widespread | young (0.x): the API may still change, small community, documented by this README |

**When Zenze is not the right choice.** You want LINQ, navigation properties or lazy loading (Zenze is a micro ORM: joins are written explicitly); you need Oracle; you rely on in-memory tests; you need optimistic concurrency built in; you want to map JSON columns to objects automatically; you need a library with years of production use behind it.

**When Zenze fits.** You want to write and read the SQL that runs, with names checked by the compiler; your team or your DBA reviews the queries; you work on MySQL, MariaDB, PostgreSQL, SQLite or SQL Server and want their features; you want typed CRUD without a context, with changes written column by column; you need schemas or tenants chosen at runtime.
