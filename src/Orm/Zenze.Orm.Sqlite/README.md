# Zenze.Orm.Sqlite

What the crudders of [Zenze](https://github.com/catinaboxsoftware/zenze) can do only on SQLite: an update that skips the rows the database refuses (`UPDATE OR IGNORE`). It adds methods to `Zenze.Orm`, on any driver.

```bash
dotnet add package Zenze.Orm.Sqlite
```

```csharp
// changes the email of a user, unless another user already has it
public sealed class UserEmails(CrudderFactory crudders)
{
    // returns false when the database skips the row
    public async Task<bool> ChangeAsync(User user, string email)
    {
        user.Email = email;
        return await crudders.Create<UserCrudder>().UpdateIgnoreAsync(user) > 0;
    }
}
```

`User` and `UserCrudder` are the classes that `zenze scaffold --singularize` generates from the table `users`.

SQLite has no such DELETE.

## More

- [The parts of the ORM](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-the-orm.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
