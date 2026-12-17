# Zenze.Migrations

The common part of the migrations of [Zenze](https://github.com/catinaboxsoftware/zenze): SQL scripts written by you, applied in order and once each, with a history table, a check that the applied scripts did not change and a lock between instances.

**You do not need to add it yourself**: add the package of your database, which brings it.

| Database | Package |
|---|---|
| MySQL | `Zenze.Migrations.MySql` |
| MariaDB | `Zenze.Migrations.MariaDb` |
| PostgreSQL | `Zenze.Migrations.PostgreSql` |
| SQLite | `Zenze.Migrations.Sqlite` |
| SQL Server | `Zenze.Migrations.SqlServer` |

## More

- [Migrations](https://github.com/catinaboxsoftware/zenze/blob/main/docs/en/migrations.md)
- [All the documentation](https://github.com/catinaboxsoftware/zenze#documentation)
