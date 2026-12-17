# Zenze.Orm.SqlServer.MicrosoftDataSqlClient

`BulkCopyAsync` for the crudders of [Zenze](https://github.com/catinaboxsoftware/zenze) on SQL Server: it loads entities with `SqlBulkCopy`, the fastest way to write many rows. It needs the Microsoft.Data.SqlClient driver, and brings `Zenze.Orm.SqlServer`.

```bash
dotnet add package Zenze.Orm.SqlServer.MicrosoftDataSqlClient
```

```csharp
// loads a list of users with SqlBulkCopy
public sealed class UserImport(CrudderFactory crudders)
{
    public async Task<int> ImportAsync(IEnumerable<User> users) => await crudders.Create<UserCrudder>().BulkCopyAsync(users);
}
```

`User` and `UserCrudder` are the classes that `zenze scaffold --singularize` generates from the table `users`.

The constraints are checked and the triggers run, as with an INSERT. The rows are not read back: to have the generated keys use `InsertManyAsync` of `Zenze.Orm`.

## More

- [The parts of the ORM](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-the-orm.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
