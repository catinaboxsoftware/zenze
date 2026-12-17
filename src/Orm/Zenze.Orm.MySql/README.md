# Zenze.Orm.MySql

What the crudders of [Zenze](https://github.com/catinaboxsoftware/zenze) can do only on MySQL and MariaDB: update and delete that skip the rows the database refuses (`UPDATE IGNORE`, `DELETE IGNORE`). It adds methods to `Zenze.Orm`, on any driver.

```bash
dotnet add package Zenze.Orm.MySql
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

On MariaDB the update is refused, because MariaDB does not tell which rows it skips; the delete works on both.

## More

- [The parts of the ORM](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/parts-of-the-orm.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
