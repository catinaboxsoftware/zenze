# From Dapper to Zenze

**English** · [Italiano](../it/from-dapper.md)

[← Zenze](../../README.md) · [Documentation](README.md)

Dapper adds methods to the connection that run SQL text and map the rows to objects by column name. The closest part of Zenze is `Zenze.Ado`: SQL text with parameters on a session. The rows are mapped by column name onto your own classes and records, or read by a function you write, or as the entities generated from the schema; the query builder writes the SQL and its parameters when you do not want to write them by hand.

| Dapper | Zenze |
|---|---|
| `connection.QueryAsync<User>(sql, new { id })` | `session.GetRowsAsync<User>(sql, new Dictionary<string, object?> { ["@id"] = id })` (mapped by column name), or `GetRowsAsync(sql, reader => new User(...), parameters)` with a function you write, or a crudder read (`SelectWhereAsync`, `SelectQueryAsync`) with the generated entity |
| `QueryFirstOrDefaultAsync<T>`, `QuerySingleAsync<T>` | `GetRowAsync<T>` (maps only the first row: add a `LIMIT` to ask the database for one), `GetDataRowViewAsync`, or the crudder's `SelectByPrimaryKeyAsync` |
| `ExecuteAsync(sql, param)` | `ExecuteAsync(sql, parameters)`, or `ExecuteAsync(query)` |
| `ExecuteScalarAsync<T>` | `GetScalarAsync<T>` |
| `ExecuteReaderAsync`, `QueryUnbufferedAsync` | `GetReaderAsync`, reading the rows one by one |
| `QueryMultipleAsync` | `GetBatchReaderAsync(queries)` (one round trip), or `GetDataSetAsync` |
| anonymous object or `DynamicParameters` | a `Dictionary<string, object?>` with the names of the SQL, or the query builder, which creates the parameters |
| list parameter (`WHERE id IN @ids`) | `AddComparison(u.Id, ids, Operator.In)`: one parameter per value, and an empty list becomes a condition always false |
| multi-mapping (`QueryAsync<A, B, R>(sql, map, splitOn: ...)`) | a SELECT of the columns you need from the joined tables, read into a DTO by column name |
| `connection.BeginTransaction()` and `transaction:` on every call | `RunInTransactionAsync`: the session gives the transaction to every command |
| `SqlMapper.AddTypeHandler` | the mapping converts numbers, enumerations, dates, GUIDs and booleans, or the read function you write converts the values; the generated entities already convert ENUM columns and the PostgreSQL types |
| Dapper.Contrib `GetAsync`, `InsertAsync`, `UpdateAsync`, `DeleteAsync` | the crudder: `SelectByPrimaryKeyAsync`, `InsertAsync` (key and defaults read back), `UpdateAsync` (only the changed columns), `DeleteAsync` |

**Step by step.** Zenze can work on a connection and a transaction you already have: `new QuerySession(new DbSession(connection, transaction), MariaDbDialect.Instance)`. When the other library begins and ends its transactions while the session lives, pass an `IExternalTransactionManager` (it shows the current transaction and begins, commits and rolls back through the other library): `new DbSession(connection, transactionManager)`. The session joins the transaction in progress, asked at every command, and when there is none `RunInTransactionAsync` begins one through the manager, so that a write of more commands is atomic there too. The session uses them as they are and leaves commit and rollback to you, so Dapper and Zenze can run in the same transaction while the code moves one query at a time.

**What you gain.** Every value goes in a parameter, also in the queries built from conditions chosen at runtime, which with Dapper are often built by concatenating strings; table and column names come from the generated maps, so a renamed column breaks the build instead of the query; and the generated reading code needs no cache of mappings built at runtime.
