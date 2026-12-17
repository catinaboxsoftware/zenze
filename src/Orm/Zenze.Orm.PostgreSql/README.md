# Zenze.Orm.PostgreSql

What the crudders of [Zenze](https://github.com/catinaboxsoftware/zenze) can do only on PostgreSQL: `BulkInsertUnnestAsync` inserts any number of entities in one statement, with an array for each column instead of a parameter for each value. It adds methods to `Zenze.Orm`, on any driver.

```bash
dotnet add package Zenze.Orm.PostgreSql
```

```csharp
// inserts a list of users in one statement
public sealed class UserImport(CrudderFactory crudders)
{
    public async Task<int> ImportAsync(IEnumerable<User> users) => await crudders.Create<UserCrudder>().BulkInsertUnnestAsync(users);
}
```

`User` and `UserCrudder` are the classes that `zenze scaffold --singularize` generates from the table `users`.

For tens of thousands of rows with Npgsql, `BulkCopyAsync` of `Zenze.Orm.PostgreSql.Npgsql` is faster.

## More

- [The parts of the ORM](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-the-orm.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
