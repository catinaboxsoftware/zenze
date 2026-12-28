using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MySqlConnector;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries.Clauses;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.Scaffolding.MySql;
using Zenze.TestFixtures;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the template crudder on a real MySQL server, so the template the code generator copies is proved against the database.
/// </summary>
/// <param name="db">The MySQL server shared by the collection</param>
[Collection("mysql")]
public sealed class TemplateCrudderMySqlTests(MySqlFixture db)
{
    /// <summary>
    /// Gives the same results as the other databases for the parts of a date, the casts to portable types and the LIKE ignoring case
    /// </summary>
    [Fact]
    public async Task RunsPortableFunctions()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await using QuerySession session = new(source, MySqlDialect.Instance);
        await PortableFunctionsScenario.RunAsync(session, "DATETIME");
    }

    /// <summary>
    /// Writes generated entities with assigned composite keys and no database value effects
    /// </summary>
    [Fact]
    public async Task WritesWithoutDatabaseValueEffects()
    {
        await using MySqlDataSource source = new(db.ConnectionString);
        await using QuerySession session = new(source, MySqlDialect.Instance);
        Assert.True(session.CanBatch);
        await ColumnMetadataScenario.RunAsync(session, new MySqlSchemaReader(tableNames: ["effect_plain"]));
    }

    /// <summary>
    /// Checks that a crudder that prepares sends its commands prepared, its batches included (the update with the reading back of the row), and with the choice back to the session it prepares nothing
    /// </summary>
    [Fact]
    public async Task PreparedCrudderPreparesItsCommandsAndBatches()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MySqlDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS template");
        await session.ExecuteAsync("CREATE TABLE template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL UNIQUE, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        FixtureEntity entity = new() { Name = "a", CreatedAt = new DateTime(2026, 1, 1) };
        await crudder.InsertAsync(entity);

        //la rilettura dopo l'update va nello stesso batch dell'update, preparato con la scelta del crudder
        long before = await PrepareScenario.CountMySqlPreparesAsync(session);
        entity.Notes = "prepared";
        Assert.Equal(1, await crudder.SetPrepared(true).UpdateAsync(entity));
        Assert.Equal(2, await PrepareScenario.CountMySqlPreparesAsync(session) - before);
        Assert.Equal("prepared", (await crudder.SelectFirstAsync())?.Notes);

        before = await PrepareScenario.CountMySqlPreparesAsync(session);
        entity.Notes = "text";
        Assert.Equal(1, await crudder.SetPrepared(null).UpdateAsync(entity));
        Assert.Equal(0, await PrepareScenario.CountMySqlPreparesAsync(session) - before);
    }

    /// <summary>
    /// Checks that the Ignore variants of the crudder skip the duplicate rows with INSERT IGNORE and UPDATE IGNORE.
    /// </summary>
    [Fact]
    public async Task IgnoreVariantsSkipTheDuplicates()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MySqlDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS template");
        await session.ExecuteAsync("CREATE TABLE template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL UNIQUE, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
        await IgnoreScenario.RunAsync(session, IgnoreModifier.Instance, IgnoreModifier.Instance);
        await session.ExecuteAsync("DELETE FROM template");
        await OrmExtensionsScenario.RunMySqlAsync(session);
    }

    /// <summary>
    /// Checks that DELETE IGNORE skips the row a foreign key protects, and does not count it among the rows deleted.
    /// </summary>
    [Fact]
    public async Task DeleteIgnoreSkipsTheProtectedRows()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = new(dataSource, MySqlDialect.Instance);
        await IgnoreScenario.RunForeignKeyAsync(session);
    }

    /// <summary>
    /// Checks that insert writes the columns set and reads back the generated key, the defaults and the generated column; update writes the changed columns and reads back the generated column,
    /// and without changes does nothing; refresh reads the row again; a copy is inserted with every column marked; the entity is read by primary key and deleted;
    /// an update that finds no row keeps the changes, so the entity can be inserted, with the auto-increment key chosen by hand.
    /// </summary>
    [Fact]
    public async Task InsertsReadsUpdatesAndDeletesOneEntity()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();

        FixtureEntity entity = new() { Name = "a", CreatedAt = new DateTime(2026, 1, 1, 10, 0, 0) };
        Assert.Equal(1, await crudder.InsertAsync(entity));
        Assert.NotEqual(0, entity.Id);
        Assert.Equal((FixtureEnums.Status.Draft, 1), (entity.Status, entity.NameLength));
        Assert.NotEqual(default, entity.UpdatedAt);

        entity.Name = "bb";
        entity.Notes = "changed";
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        Assert.Equal(2, entity.NameLength);
        Assert.Equal(0, await crudder.UpdateAsync(entity));
        await session.ExecuteAsync("UPDATE template SET notes = 'elsewhere'");
        Assert.True(await crudder.RefreshAsync(entity));
        Assert.Equal("elsewhere", entity.Notes);
        entity.Notes = "changed";
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        FixtureEntity? read = await crudder.SelectByPrimaryKeyAsync(entity.Id);
        Assert.NotNull(read);
        Assert.Equal(("bb", "changed", entity.CreatedAt), (read.Name, read.Notes, read.CreatedAt));

        //copio la riga letta: segno tutte le colonne e azzero la chiave, così il database ne genera una nuova
        read.MarkAllColumnsChanged();
        read.Id = 0;
        Assert.Equal(1, await crudder.InsertAsync(read));
        Assert.NotEqual(entity.Id, read.Id);
        Assert.Equal(1, await crudder.DeleteAsync(read));

        Assert.Equal(1, await crudder.DeleteAsync(entity));
        Assert.Null(await crudder.SelectByPrimaryKeyAsync(entity.Id));

        //un update che non trova la riga lascia le modifiche segnate, così l'entità si può inserire, anche con la chiave scelta a mano
        FixtureEntity upsert = new() { Id = entity.Id, Name = "again", CreatedAt = new DateTime(2026, 1, 2) };
        Assert.Equal(0, await crudder.UpdateAsync(upsert));
        Assert.Equal(1, await crudder.InsertAsync(upsert));
        Assert.Equal(("again", entity.Id), ((await crudder.SelectByPrimaryKeyAsync(entity.Id))?.Name, upsert.Id));

        //leggo le righe su oggetti con il mapping per nome, su un database vero
        await RowMappingScenario.RunAsync(session);
    }

    /// <summary>
    /// Checks that more entities are inserted, paged in key order, filtered, counted, updated and deleted by conditions; deleting without conditions is refused.
    /// </summary>
    [Fact]
    public async Task WorksOnMoreEntities()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>("t");
        FixtureTableMap table = crudder.Table;

        Assert.Equal(5, await crudder.InsertManyAsync(Enumerable.Range(1, 5).Select(i => new FixtureEntity { Name = $"n{i}", CreatedAt = new DateTime(2026, 1, i) })));
        Assert.Equal(new[] { "n2", "n3" }, (await crudder.SelectAllAsync(limit: 2, offset: 1)).Select(entity => entity.Name).ToArray());

        PredicateCollection recent = new PredicateCollection().AddComparison(table.CreatedAt, new DateTime(2026, 1, 4), Operator.GreaterThanOrEqual);
        Assert.Equal(new[] { "n4", "n5" }, (await crudder.SelectWhereAsync(recent)).Select(entity => entity.Name).ToArray());
        Assert.Equal(2, await crudder.CountWhereAsync(recent));

        //ordino per una colonna, poi per chiave primaria, e verifico l'esistenza senza leggere l'entità
        Assert.Equal(new[] { "n5", "n4" }, (await crudder.SelectWhereAsync(recent, orderBy: [(table.Name, SortDirection.Descending)])).Select(entity => entity.Name).ToArray());
        Assert.True(await crudder.ExistsWhereAsync(recent));
        Assert.True(await crudder.ExistsAsync());
        Assert.False(await crudder.ExistsWhereAsync(new PredicateCollection().AddComparison(table.Name, "missing")));
        Assert.Equal("n4", (await crudder.SelectFirstWhereAsync(recent))?.Name);
        Assert.Equal("n5", (await crudder.SelectFirstWhereAsync(recent, [(table.Name, SortDirection.Descending)]))?.Name);
        Assert.Equal("n1", (await crudder.SelectFirstAsync())?.Name);
        Assert.Null(await crudder.SelectFirstWhereAsync(new PredicateCollection().AddComparison(table.Name, "missing")));

        //un lock di riga vale solo in una transazione: fuori da una transazione la lettura è rifiutata, dentro funziona
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.SelectByPrimaryKeyAsync(1, LockMode.Update));
        await session.RunInTransactionAsync(async ct =>
        {
            Assert.Equal("n1", (await crudder.SelectByPrimaryKeyAsync(1, LockMode.Update, cancellationToken: ct))?.Name);
            Assert.Equal(2, (await crudder.SelectWhereAsync(recent, lockMode: LockMode.Share, cancellationToken: ct)).Count);
        });

        List<FixtureEntity> all = await crudder.SelectAllAsync();
        all.ForEach(entity => entity.Notes = "bulk");
        Assert.Equal(5, await crudder.UpdateManyAsync(all));
        Assert.Equal(5, await crudder.CountWhereAsync(new PredicateCollection().AddComparison(table.Notes, "bulk")));

        Assert.Equal(2, await crudder.DeleteWhereAsync(recent));
        Assert.Equal(3, await crudder.CountAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.DeleteWhereAsync(new PredicateCollection()));
    }

    /// <summary>
    /// Checks that rows are read by column name: a column added before the others does not shift the values, and a query may return the columns in any order.
    /// </summary>
    [Fact]
    public async Task ReadsColumnsByName()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        await session.ExecuteAsync("ALTER TABLE template ADD COLUMN extra VARCHAR(20) NOT NULL DEFAULT 'extra' FIRST");
        await crudder.InsertAsync(new FixtureEntity { Name = "a", Notes = "n", CreatedAt = new DateTime(2026, 1, 1) });

        FixtureEntity read = Assert.Single(await crudder.SelectAllAsync());
        Assert.Equal(("a", "n"), (read.Name, read.Notes));
        read = Assert.Single(await crudder.SelectQueryAsync(new SelectQuery().SelectAllColumns(crudder.Table).From(crudder.Table)));
        Assert.Equal(("a", "n"), (read.Name, read.Notes));
        read = Assert.Single(await crudder.SelectQueryAsync(new SelectQuery().SelectRaw("name_length", "updated_at", "status", "created_at", "notes", "name", "id").From(crudder.Table)));
        Assert.Equal(("a", "n", new DateTime(2026, 1, 1)), (read.Name, read.Notes, read.CreatedAt));
    }

    /// <summary>
    /// Joins on MySQL: an INNER JOIN towards children repeats the entities, the Distinct methods read and count them once,
    /// a LEFT JOIN with IS NULL keeps the entities without related rows, and a chained join filters through a table joined before.
    /// </summary>
    [Fact]
    public async Task JoinsTables()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        await session.ExecuteAsync("DROP TABLE IF EXISTS template_note");
        await session.ExecuteAsync("CREATE TABLE template_note (id INT AUTO_INCREMENT PRIMARY KEY, template_id INT NOT NULL, active TINYINT(1) NOT NULL)");
        CrudderFactory crudders = new(session);
        await crudders.Create<FixtureCrudder>().InsertManyAsync(new[] { "a", "b", "c" }.Select(name => new FixtureEntity { Name = name, CreatedAt = new DateTime(2026, 1, 1) }));
        await session.ExecuteAsync("INSERT INTO template_note (template_id, active) VALUES (1, 1), (1, 1), (2, 0)");

        FixtureCrudder withActive = crudders.Create<FixtureCrudder>("t");
        TestNoteTableMap notes = new TableMapFactory().Create<TestNoteTableMap>("n");
        withActive.JoinTableMap(notes, withActive.Table.Id, notes.TemplateId);
        PredicateCollection active = new PredicateCollection().AddComparison(notes.Active, true);
        Assert.Equal(new[] { "a", "a" }, (await withActive.SelectWhereAsync(active)).Select(entity => entity.Name).ToArray());
        Assert.Equal(new[] { "a" }, (await withActive.SelectDistinctWhereAsync(active)).Select(entity => entity.Name).ToArray());
        Assert.Equal(2, await withActive.CountWhereAsync(active));
        Assert.Equal(1, await withActive.CountDistinctWhereAsync(active));

        FixtureCrudder withoutActive = crudders.Create<FixtureCrudder>("t");
        notes = new TableMapFactory().Create<TestNoteTableMap>("n");
        withoutActive.JoinTableMap(notes, new PredicateCollection().AddRelation(notes.TemplateId, withoutActive.Table.Id).AddComparison(notes.Active, true), JoinType.Left);
        Assert.Equal(new[] { "b", "c" }, (await withoutActive.SelectWhereAsync(new PredicateCollection().AddIsNull(notes.Id))).Select(entity => entity.Name).ToArray());

        //collego alle note una seconda mappa delle note sulla chiave primaria, in catena, e filtro sulla seconda
        FixtureCrudder chained = crudders.Create<FixtureCrudder>("t");
        TestNoteTableMap childNotes = new TableMapFactory().Create<TestNoteTableMap>("c");
        TestNoteTableMap sameNotes = new TableMapFactory().Create<TestNoteTableMap>("m");
        chained.JoinTableMap(childNotes, chained.Table.Id, childNotes.TemplateId).JoinTableMap(sameNotes, childNotes.Id, sameNotes.Id);
        Assert.Equal(new[] { "b" }, (await chained.SelectWhereAsync(new PredicateCollection().AddComparison(sameNotes.Active, false))).Select(entity => entity.Name).ToArray());
    }

    /// <summary>
    /// Checks that the hooks see every write with the entity, its key and the columns with their old and new values, in the transaction of the write:
    /// a failing hook rolls the write back. InsertManyAsync sends the inserts in a batch and reads back the key, the defaults and the generated column of every entity.
    /// </summary>
    [Fact]
    public async Task HooksSeeEveryWrite()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        RecordingHook hook = new();
        CrudderFactory crudders = new(session, hooks: [hook]);
        FixtureCrudder crudder = crudders.Create<FixtureCrudder>();

        FixtureEntity entity = new() { Name = "a", CreatedAt = new DateTime(2026, 1, 1) };
        await crudder.InsertAsync(entity);
        entity.Name = "b";
        await crudder.UpdateAsync(entity);
        await crudder.DeleteAsync(entity);
        Assert.Equal(new[] { CrudderAction.Insert, CrudderAction.Update, CrudderAction.Delete }, hook.Changes.Select(change => change.Action));
        Assert.Equal(new object?[] { entity.Id }, hook.Changes[0].PrimaryKey);
        Assert.Equal(new[] { ("name", (object?)null, (object?)"a"), ("created_at", null, new DateTime(2026, 1, 1)) }, hook.Changes[0].Changes.Select(change => (change.Column.Name, change.OldValue, change.NewValue)));
        Assert.Equal(("name", (object?)"a", (object?)"b"), (hook.Changes[1].Changes.Single().Column.Name, hook.Changes[1].Changes.Single().OldValue, hook.Changes[1].Changes.Single().NewValue));
        Assert.Empty(hook.Changes[2].Changes);

        //inserisco più entità in un batch, rileggendo chiave, default e colonna generata di ognuna
        List<FixtureEntity> many = [.. new[] { "x", "yy", "zzz" }.Select(name => new FixtureEntity { Name = name, CreatedAt = new DateTime(2026, 1, 2) })];
        Assert.Equal(3, await crudder.InsertManyAsync(many));
        Assert.Equal(3, many.Select(item => item.Id).Distinct().Count(id => id > 0));
        Assert.Equal(new[] { 1, 2, 3 }, many.Select(item => item.NameLength));
        Assert.All(many, item => Assert.Equal(FixtureEnums.Status.Draft, item.Status));
        Assert.Equal(6, hook.Changes.Count);

        //verifico che un hook che fallisce annulli la scrittura
        hook.Fails = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.InsertAsync(new FixtureEntity { Name = "rolled back", CreatedAt = new DateTime(2026, 1, 3) }));
        Assert.Equal(3, await crudder.CountAsync());
    }

    /// <summary>
    /// Checks that a crudder on a table of another schema (on MySQL, another database) of the same connection inserts and reads back the key and the generated column there,
    /// updates and refreshes there, and joins the same table of the default schema in one query; a crudder created on an existing map uses it.
    /// </summary>
    [Fact]
    public async Task WorksOnTheTablesOfAnotherSchema()
    {
        //uso root, che può creare un altro database sullo stesso server
        await using MySqlDataSource dataSource = new(new MySqlConnectionStringBuilder(db.ConnectionString) { UserID = "root" }.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        await session.ExecuteAsync("DROP DATABASE IF EXISTS zenze_tenant_b");
        await session.ExecuteAsync("CREATE DATABASE zenze_tenant_b");
        await session.ExecuteAsync("CREATE TABLE zenze_tenant_b.template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
        CrudderFactory crudders = new(session, new TableMapFactory(session, "zenze_tenant_b"));
        FixtureCrudder tenantCrudder = crudders.Create<FixtureCrudder>();

        FixtureEntity entity = new() { Name = "abc", CreatedAt = new DateTime(2026, 1, 1) };
        Assert.Equal(1, await tenantCrudder.InsertAsync(entity));
        Assert.Equal((1, 3), (entity.Id, entity.NameLength));
        entity.Name = "abcd";
        Assert.Equal(1, await tenantCrudder.UpdateAsync(entity));
        Assert.Equal(4, entity.NameLength);
        Assert.True(await tenantCrudder.RefreshAsync(entity));
        Assert.Equal((0, 1), (await crudders.Create<FixtureCrudder>(null, null).CountAsync(), await tenantCrudder.CountAsync()));

        //unisco la tabella del database di default a quella dell'altro database nella stessa query
        FixtureCrudder defaultCrudder = crudders.Create<FixtureCrudder>("d", null);
        await defaultCrudder.InsertAsync(new FixtureEntity { Name = "abcd", CreatedAt = new DateTime(2026, 1, 2) });
        FixtureTableMap tenantTable = crudders.TableMapFactory.Create<FixtureTableMap>("b");
        Assert.Equal(1, await defaultCrudder.JoinTableMap(tenantTable, defaultCrudder.Table.Name, tenantTable.Name).CountAsync());

        //con i due tipi scritti per esteso il crudder usa la stessa mappa, con il suo alias e il suo schema
        FixtureCrudder sameMapCrudder = crudders.Create<FixtureCrudder, FixtureTableMap>(tenantTable);
        Assert.Same(tenantTable, sameMapCrudder.Table);
        Assert.Equal("abcd", Assert.Single(await sameMapCrudder.SelectWhereAsync(new PredicateCollection().AddComparison(tenantTable.Name, "abcd"))).Name);
        await session.ExecuteAsync("DROP DATABASE zenze_tenant_b");
    }

    /// <summary>
    /// Checks that insert sends the INSERT and the select of the row in one batch, without a transaction, and still reads back the generated key and the generated column.
    /// </summary>
    [Fact]
    public async Task InsertReadsTheRowBackInOneRoundTrip()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        FixtureEntity entity = new() { Name = "batched", CreatedAt = new DateTime(2026, 1, 1, 10, 0, 0) };

        //conto i comandi del server sulla connessione della sessione prima e dopo l'insert
        long commitBefore = await GetCommitCountAsync(session);
        Assert.Equal(1, await crudder.InsertAsync(entity));
        long commitAfter = await GetCommitCountAsync(session);
        Assert.Equal(commitBefore, commitAfter);
        Assert.True(entity.Id > 0);
        Assert.Equal(7, entity.NameLength);
    }

    /// <summary>
    /// Checks that update, which sends the UPDATE and the select of the row in one batch, reads back the generated column and leaves the entity alone when no row is found.
    /// </summary>
    [Fact]
    public async Task UpdateReadsTheGeneratedColumnAndSkipsMissingRows()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        FixtureEntity entity = new() { Name = "a", CreatedAt = new DateTime(2026, 1, 1, 10, 0, 0) };
        Assert.Equal(1, await crudder.InsertAsync(entity));

        //rileggo la colonna generata dalla riga aggiornata
        entity.Name = "longer";
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        Assert.Equal(6, entity.NameLength);

        //su una riga che non esiste non conto né leggo nulla e lascio le modifiche segnate
        FixtureEntity missing = new() { Id = entity.Id + 100, Name = "none", CreatedAt = new DateTime(2026, 1, 2) };
        Assert.Equal(0, await crudder.UpdateAsync(missing));
        Assert.Equal(0, missing.NameLength);
        Assert.Equal(1, await crudder.InsertAsync(missing));
        Assert.Equal("none", (await crudder.SelectByPrimaryKeyAsync(missing.Id))?.Name);
    }

    /// <summary>
    /// Checks that with a hook, the batched insert and update read the row back and run the hook for each write, and a failing hook rolls both writes back.
    /// </summary>
    [Fact]
    public async Task BatchedWritesWithAHookAreRolledBackWhenTheHookFails()
    {
        await using MySqlDataSource dataSource = new(db.ConnectionString);
        await using QuerySession session = await CreateSessionWithTableAsync(dataSource);
        RecordingHook hook = new();
        FixtureCrudder crudder = new CrudderFactory(session, hooks: [hook]).Create<FixtureCrudder>();
        FixtureEntity entity = new() { Name = "abc", CreatedAt = new DateTime(2026, 1, 1, 10, 0, 0) };
        Assert.Equal(1, await crudder.InsertAsync(entity));
        Assert.Equal(3, entity.NameLength);
        entity.Name = "abcdef";
        Assert.Equal(1, await crudder.UpdateAsync(entity));
        Assert.Equal(6, entity.NameLength);
        Assert.Equal(2, hook.Changes.Count);

        //con un hook che fallisce l'update viene annullato, e così l'insert
        hook.Fails = true;
        entity.Name = "changed";
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.UpdateAsync(entity));
        Assert.Equal("abcdef", (await crudder.SelectByPrimaryKeyAsync(entity.Id))?.Name);
        FixtureEntity failing = new() { Name = "never", CreatedAt = new DateTime(2026, 1, 2) };
        await Assert.ThrowsAsync<InvalidOperationException>(() => crudder.InsertAsync(failing));
        Assert.Equal(1L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM template"));
    }

    /// <summary>
    /// Gets the number of COMMIT statements the server ran on the connection of a session
    /// </summary>
    /// <param name="session">The session</param>
    /// <returns>The number of commits</returns>
    private static async Task<long> GetCommitCountAsync(QuerySession session)
    {
        List<string> rows = await session.GetRowsAsync("SHOW SESSION STATUS LIKE 'Com_commit'", reader => reader.GetString(1));
        return long.Parse(rows[0]);
    }

    /// <summary>
    /// Opens a session and creates an empty template table, with the columns of the template map.
    /// </summary>
    /// <param name="dataSource">The data source of the test server</param>
    /// <returns>The session</returns>
    private static async Task<QuerySession> CreateSessionWithTableAsync(MySqlDataSource dataSource)
    {
        QuerySession session = new(dataSource, MySqlDialect.Instance);
        await session.ExecuteAsync("DROP TABLE IF EXISTS template");
        await session.ExecuteAsync("CREATE TABLE template (id INT AUTO_INCREMENT PRIMARY KEY, name VARCHAR(50) NOT NULL, notes VARCHAR(200) NULL, created_at DATETIME NOT NULL, status ENUM('draft','published') NOT NULL DEFAULT 'draft', updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP, name_length INT AS (CHAR_LENGTH(name)) VIRTUAL)");
        return session;
    }
}
