# Zenze.Orm.PostgreSql.Npgsql

`BulkCopyAsync` for the crudders of [Zenze](https://github.com/catinaboxsoftware/zenze) on PostgreSQL: it loads entities with the binary `COPY`, the fastest way to write many rows. It needs the Npgsql driver, and brings `Zenze.Orm.PostgreSql`.

```bash
dotnet add package Zenze.Orm.PostgreSql.Npgsql
```

```csharp
// loads a list of users with the binary COPY
public sealed class UserImport(CrudderFactory crudders)
{
    public async Task<int> ImportAsync(IEnumerable<User> users) => await crudders.Create<UserCrudder>().BulkCopyAsync(users);
}
```

`User` and `UserCrudder` are the classes that `zenze scaffold --singularize` generates from the table `users`.

COPY writes all the rows or none, and does not read them back: to have the generated keys use `InsertManyAsync` of `Zenze.Orm`.

## More

- [The parts of the ORM](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-the-orm.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
