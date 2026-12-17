# Zenze.Orm.SqlServer

What the crudders of [Zenze](https://github.com/catinaboxsoftware/zenze) can do only on SQL Server: `InsertIdentityAsync` inserts an entity with the identity key you choose, which SQL Server otherwise refuses. It adds methods to `Zenze.Orm`, on any driver.

```bash
dotnet add package Zenze.Orm.SqlServer
```

```csharp
// creates a user with a chosen key, e.g. to keep the one of another database
public sealed class UserImport(CrudderFactory crudders)
{
    public async Task CreateAsync(int id, string email)
    {
        User user = new() { Id = id, Email = email };
        await crudders.Create<UserCrudder>().InsertIdentityAsync(user);
    }
}
```

`User` and `UserCrudder` are the classes that `zenze scaffold --singularize` generates from the table `users`.

It needs the permission to alter the table. To load many rows use `BulkCopyAsync` of `Zenze.Orm.SqlServer.MicrosoftDataSqlClient`.

## More

- [The parts of the ORM](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-the-orm.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
