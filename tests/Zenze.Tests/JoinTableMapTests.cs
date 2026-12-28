using System;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries.Clauses;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the SQL of the joins of a crudder: plain joins of any type, chained on tables joined before, the Distinct reads and counts,
/// and the checks on the tables and columns used.
/// </summary>
public sealed class JoinTableMapTests
{
    /// <summary>
    /// Holds the columns read by the crudder on the template table.
    /// </summary>
    private const string TEMPLATE_COLUMNS = "`template`.`id`, `template`.`name`, `template`.`notes`, `template`.`created_at`, `template`.`status`, `template`.`updated_at`, `template`.`name_length`";

    /// <summary>
    /// Joins are added as written, one after the other, and the conditions of the read may use the columns of every joined table.
    /// </summary>
    [Fact]
    public async Task ChainsJoinsAsWritten()
    {
        (RecordingDbSession recording, FixtureCrudder crudder) = CreateCrudder();
        TestTableMap sessions = new("sessions", "s", "id", "template_id", "device_id", "active");
        TestTableMap devices = new("devices", "d", "id", "kind");

        await crudder.JoinTableMap(sessions, crudder.Table.Id, sessions["template_id"])
            .JoinTableMap(devices, sessions["device_id"], devices["id"], JoinType.Left)
            .SelectWhereAsync(new PredicateCollection().AddComparison(sessions["active"], true).AddComparison(devices["kind"], "phone"));

        Assert.Equal($"/* FixtureCrudder.SelectWhereAsync */ SELECT {TEMPLATE_COLUMNS} FROM `template` INNER JOIN `sessions` AS `s` ON `s`.`template_id` = `template`.`id` LEFT JOIN `devices` AS `d` ON `d`.`id` = `s`.`device_id` WHERE `s`.`active` = @p0 AND `d`.`kind` = @p1 ORDER BY `template`.`id` ASC", recording.Sql[0]);
    }

    /// <summary>
    /// Checks that a composite key joins on every pair, and a condition written by the caller is used as it is.
    /// </summary>
    [Fact]
    public async Task JoinsOnCompositeKeysAndConditions()
    {
        (RecordingDbSession recording, FixtureCrudder crudder) = CreateCrudder();
        TestTableMap notes = new("notes", "n", "template_id", "template_name", "active");
        TestTableMap owners = new("owners", "o", "code");

        await crudder.JoinTableMap(notes, [(crudder.Table.Id, notes["template_id"]), (crudder.Table.Name, notes["template_name"])], JoinType.Left)
            .JoinTableMap(owners, new PredicateCollection().AddRelation(owners["code"], crudder.Table.Name))
            .SelectWhereAsync(new PredicateCollection().AddIsNull(notes["template_id"]));

        Assert.Equal($"/* FixtureCrudder.SelectWhereAsync */ SELECT {TEMPLATE_COLUMNS} FROM `template` LEFT JOIN `notes` AS `n` ON `n`.`template_id` = `template`.`id` AND `n`.`template_name` = `template`.`name` INNER JOIN `owners` AS `o` ON `o`.`code` = `template`.`name` WHERE `n`.`template_id` IS NULL ORDER BY `template`.`id` ASC", recording.Sql[0]);
    }

    /// <summary>
    /// Checks that the Distinct methods read and count each entity once, the plain ones keep a row for each joined row.
    /// </summary>
    [Fact]
    public async Task DistinctMethodsReadAndCountEachEntityOnce()
    {
        (RecordingDbSession recording, FixtureCrudder crudder) = CreateCrudder();
        TestTableMap sessions = new("sessions", "s", "template_id");
        crudder.JoinTableMap(sessions, crudder.Table.Id, sessions["template_id"]);

        await crudder.SelectDistinctAllAsync(limit: 10);
        await crudder.CountAsync();
        await crudder.CountDistinctAsync();

        Assert.Equal($"/* FixtureCrudder.SelectDistinctAllAsync */ SELECT DISTINCT {TEMPLATE_COLUMNS} FROM `template` INNER JOIN `sessions` AS `s` ON `s`.`template_id` = `template`.`id` ORDER BY `template`.`id` ASC LIMIT 10", recording.Sql[0]);
        Assert.Equal("/* FixtureCrudder.CountAsync */ SELECT COUNT(*) FROM `template` INNER JOIN `sessions` AS `s` ON `s`.`template_id` = `template`.`id`", recording.Sql[1]);
        Assert.Equal("/* FixtureCrudder.CountDistinctAsync */ SELECT COUNT(DISTINCT `template`.`id`) FROM `template` INNER JOIN `sessions` AS `s` ON `s`.`template_id` = `template`.`id`", recording.Sql[2]);
    }

    /// <summary>
    /// Checks that with a composite primary key the entities are counted as a derived table of the distinct keys, which every database accepts.
    /// </summary>
    [Fact]
    public async Task CountsDistinctCompositeKeysAsDerivedTable()
    {
        RecordingDbSession recording = new();
        PairCrudder crudder = new CrudderFactory(new QuerySession(recording, MySqlDialect.Instance)).Create<PairCrudder>("p");
        TestTableMap sessions = new("sessions", "s", "first");
        await crudder.JoinTableMap(sessions, crudder.Table.First, sessions["first"]).CountDistinctAsync();

        Assert.Equal("/* PairCrudder.CountDistinctAsync */ SELECT COUNT(*) FROM (SELECT DISTINCT `p`.`first`, `p`.`second` FROM `pair` AS `p` INNER JOIN `sessions` AS `s` ON `s`.`first` = `p`.`first`) AS `count_source`", recording.Sql[0]);
    }

    /// <summary>
    /// Checks that a name (alias or table) is used once, a join has a condition and is not CROSS, the columns must belong to the joined table and to a table already in the query,
    /// and deleting by conditions refuses the joins.
    /// </summary>
    [Fact]
    public async Task RefusesWrongTablesAndColumns()
    {
        (_, FixtureCrudder crudder) = CreateCrudder();
        TestTableMap sessions = new("sessions", "s", "id", "template_id");
        TestTableMap devices = new("devices", "d", "id", "session_id");

        Assert.Throws<ArgumentException>(() => crudder.JoinTableMap(sessions, crudder.Table.Id, devices["id"]));
        Assert.Throws<ArgumentException>(() => crudder.JoinTableMap(devices, sessions["id"], devices["session_id"]));
        crudder.JoinTableMap(sessions, crudder.Table.Id, sessions["template_id"]);
        Assert.Throws<ArgumentException>(() => crudder.JoinTableMap(new TestTableMap("other", "s", "id"), new PredicateCollection().AddRaw("1 = 1")));
        FixtureTableMap sameTable = new TableMapFactory().Create<FixtureTableMap>();
        Assert.Throws<ArgumentException>(() => crudder.JoinTableMap(sameTable, crudder.Table.Id, sameTable.Id));
        Assert.Throws<ArgumentException>(() => crudder.JoinTableMap(new TestTableMap("owners", "o", "id"), new PredicateCollection()));
        Assert.Throws<ArgumentException>(() => crudder.JoinTableMap(new TestTableMap("owners", "o", "id"), new PredicateCollection().AddRaw("1 = 1"), JoinType.Cross));
        Assert.Throws<ArgumentException>(() => crudder.JoinTableMap(devices, [], JoinType.Inner));
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.DeleteWhereAsync(new PredicateCollection().AddComparison(crudder.Table.Id, 1)));
    }

    /// <summary>
    /// Checks that the factories create a new map for each crudder and each call, with the given alias.
    /// </summary>
    [Fact]
    public void FactoriesCreateNewMaps()
    {
        CrudderFactory factory = new(new QuerySession(new RecordingDbSession(), MySqlDialect.Instance));
        FixtureCrudder first = factory.Create<FixtureCrudder>("t");
        FixtureCrudder second = factory.Create<FixtureCrudder>();

        Assert.NotSame(first.Table, second.Table);
        Assert.Equal("t", first.Table.GetAlias());
        Assert.NotSame(new TableMapFactory().Create<FixtureTableMap>("a"), new TableMapFactory().Create<FixtureTableMap>("a"));
    }

    /// <summary>
    /// Creates a template crudder on a recording session with the MySQL dialect.
    /// </summary>
    /// <returns>The recording session and the crudder</returns>
    private static (RecordingDbSession Recording, FixtureCrudder Crudder) CreateCrudder()
    {
        RecordingDbSession recording = new();
        return (recording, new CrudderFactory(new QuerySession(recording, MySqlDialect.Instance)).Create<FixtureCrudder>());
    }
}
