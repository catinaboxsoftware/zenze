using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;
using Zenze.Cli;
using Zenze.Queries.Sessions;

namespace Zenze.IntegrationTests;

/// <summary>
/// Generates with the command the reader of a view and a column read as an object from its JSON text, then compiles and runs them, the same on every database
/// </summary>
public static class GeneratedReadsScenario
{
    /// <summary>
    /// Holds the program compiled with the generated code: it throws at the first result different from the expected one
    /// </summary>
    private const string RUNNER = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Reads.Data.Crudders;
        using Reads.Data.Entities;
        using Reads.Data.Readers;
        using Reads.Data.TableMaps;
        using Zenze.Orm;
        using Zenze.Queries.Clauses;
        using Zenze.Queries.Modifiers;
        using Zenze.Queries.Sessions;
        using Zenze.Queries.Statements;
        using Zenze.Queries.Predicates;

        namespace Reads.Models
        {
            public sealed class Address
            {
                public string City { get; set; } = "";
                public List<string> Lines { get; set; } = [];
            }
        }

        public static class ReadsRunner
        {
            private static void Check(object? expected, object? actual, string what)
            {
                if (!Equals(expected, actual)) throw new InvalidOperationException($"{what}: expected {expected}, actual {actual}");
            }

            public static async Task RunAsync(QuerySession session)
            {
                CrudderFactory crudders = new(session);
                RdPeopleCrudder people = crudders.Create<RdPeopleCrudder>();
                RdPeople anna = new() { Id = 1, Name = "Anna", Address = new() { City = "Forlì", Lines = ["via 'Roma' \"1\"", "λ"] }, Tags = ["a", "b"] };
                await people.InsertAsync(anna);
                await people.BulkInsertAsync([new RdPeople { Id = 2, Name = "Bo", Address = new() { City = "Bari" }, Tags = null }, new RdPeople { Id = 3, Name = "Cy", Address = new() }]);
                await people.UpsertAsync(new RdPeople { Id = 4, Name = "Di", Address = new() { City = "Como" }, Tags = [] });
                RdPeople read = await people.SelectByPrimaryKeyAsync(1) ?? throw new InvalidOperationException("no row");
                Check("Forlì via 'Roma' \"1\" λ a,b", $"{read.Address?.City} {string.Join(" ", read.Address?.Lines ?? [])} {string.Join(",", read.Tags ?? [])}", "object read");
                Check(true, (await people.SelectByPrimaryKeyAsync(2))?.Tags == null, "NULL read");

                //il testo JSON null si legge come null anche per un tipo di valore
                await session.ExecuteAsync("UPDATE rd_people SET score = CASE id WHEN 1 THEN '7' ELSE 'null' END WHERE id < 3".Replace("END", session.Provider == Zenze.Ado.DatabaseProvider.PostgreSql ? "END::jsonb" : "END"));
                Check("7,,", string.Join(",", (await people.SelectAllAsync(limit: 3)).Select(row => row.Score)), "value type read");

                //una modifica dentro l'oggetto non si vede finché non lo si assegna di nuovo
                (read.Address ?? throw new InvalidOperationException("no address")).City = "Cesena";
                Check(0, await people.UpdateAsync(read), "change inside the object");
                read.Address = read.Address;
                Check(1, await people.UpdateAsync(read), "object assigned again");
                Check(1L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM rd_people WHERE address LIKE '%\"city\"%Cesena%'".Replace("address LIKE", session.Provider == Zenze.Ado.DatabaseProvider.PostgreSql ? "address::text LIKE" : "address LIKE")), "JSON in the database");

                RdNamesReader names = crudders.Create<RdNamesReader>();
                Check("Anna 1,Bo 2,Cy 3,Di 4", string.Join(",", (await names.SelectAllAsync(orderBy: [(names.Table.Name, SortDirection.Ascending)])).Select(row => $"{row.Name} {row.Id}")), "rows of the view");
                Check("Cesena", (await names.SelectFirstWhereAsync(names.Table.Name.EqualTo("Anna")))?.Address?.City, "object of the view");
                Check((4L, 4L, true, false), (await names.CountAsync(), await names.CountWhereAsync(names.Table.Id.GreaterThan(0)), await names.ExistsAsync(), await names.ExistsWhereAsync(names.Table.Id.EqualTo(9))), "counts");
                Check("Bo", (await names.SelectWhereAsync(new PredicateCollection(), limit: 1, offset: 1, orderBy: [(names.Table.Name, SortDirection.Ascending)])).Single().Name, "page");
                int streamed = 0;
                await foreach (RdNames row in names.SelectStreamingAllAsync()) streamed++;
                Check(4, streamed, "rows one at a time");

                //una vista entra in un batch e nelle join come una tabella
                RdNamesReader joined = crudders.Create<RdNamesReader>("n");
                RdPeopleTableMap p = new("p");
                joined.JoinTableMap(p, joined.Table.Id, p.Id);
                Check("Bo", (await joined.SelectWhereAsync(p.Name.EqualTo("Bo"))).Single().Name, "join");
                CrudderBatch batch = crudders.CreateBatch();
                BatchRows<RdNames> first = batch.Add(names, names.CreateSelectQuery(names.Table.Id.EqualTo(1)));
                BatchRows<RdPeople> second = batch.Add(people, people.CreateSelectQuery(people.Table.Id.EqualTo(2)));
                await batch.ExecuteAsync();
                Check("Anna Bo", $"{first.Rows.Single().Name} {second.Rows.Single().Name}", "batch");
                RdTotalsReader totals = crudders.Create<RdTotalsReader>();
                Check(4L, Convert.ToInt64((await totals.SelectAllAsync()).Single().People), "calculated column");
                Check(1L, await totals.CountDistinctAsync(), "distinct rows");
            }
        }
        """;

    /// <summary>
    /// Creates the table and the views, generates and compiles the code, and runs it
    /// </summary>
    /// <param name="session">The session on a database without unsupported tables</param>
    /// <param name="provider">The provider of the command line</param>
    /// <param name="connectionString">The connection string</param>
    /// <param name="json">The type of the columns with JSON text</param>
    /// <returns>The task</returns>
    public static async Task RunAsync(QuerySession session, string provider, string connectionString, string json)
    {
        await session.ExecuteAsync($"CREATE TABLE rd_people (id INT NOT NULL PRIMARY KEY, name VARCHAR(50) NOT NULL, address {json} NOT NULL, tags {json} NULL, score {json} NULL)");
        await session.ExecuteAsync("CREATE VIEW rd_names AS SELECT id, name, address FROM rd_people");
        await session.ExecuteAsync($"CREATE VIEW rd_totals AS SELECT CAST(COUNT(*) AS {(provider is "mysql" or "mariadb" ? "SIGNED" : "INTEGER")}) AS people FROM rd_people");
        string directory = Directory.CreateTempSubdirectory("zenze-reads-").FullName;
        ScaffoldArguments Parse(params string[] options) => ScaffoldArguments.Parse(["scaffold", "--provider", provider, "--output", directory, "--namespace", "Reads.Data", .. options], connectionString);
        string[] json1 = ["--json-column", "rd_people.address=Reads.Models.Address", "--json-column", "rd_people.tags=System.Collections.Generic.List<string>", "--json-column", "rd_people.score=System.Int32"];
        try
        {
            //senza chiederle le viste non si generano
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse(), new StringWriter()));
            Assert.False(Directory.Exists(Path.Combine(directory, "Readers")));
            foreach (string[] wrong in new string[][] { ["--view", "rd_missing"], ["--view", "rd_people"], ["--json-column", "rd_people.id=System.Object"], ["--json-column", "rd_people.missing=System.Object"] })
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => ScaffoldRunner.RunAsync(Parse(wrong), new StringWriter()));
            }

            //una vista per nome, poi tutte, e togliendole i file spariscono
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse("--view", "rd_names"), new StringWriter()));
            Assert.True(File.Exists(Path.Combine(directory, "Readers", "Generated", "RdNamesReader.g.cs")));
            Assert.False(File.Exists(Path.Combine(directory, "Readers", "Generated", "RdTotalsReader.g.cs")));
            string[] options = [.. json1, "--json-column", "rd_names.address=Reads.Models.Address", "--view", "*"];
            StringWriter output = new();
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse(options), output));
            Assert.Contains("and 2 views", output.ToString());
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse([.. options, "--check"]), new StringWriter()));
            Assembly assembly = GeneratedCode.Compile(directory, [RUNNER]);
            MethodInfo run = assembly.GetType("ReadsRunner")?.GetMethod("RunAsync") ?? throw new InvalidOperationException("The runner was not compiled");
            await (Task)(run.Invoke(null, [session]) ?? throw new InvalidOperationException("The runner returned nothing"));
            Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse(json1), new StringWriter()));

            //una vista che il database non riesce più a leggere ferma il comando, dove il database lo permette, invece di generare una classe vuota
            if (provider is "mysql" or "mariadb")
            {
                await session.ExecuteAsync("CREATE TABLE rd_gone (id INT PRIMARY KEY)");
                await session.ExecuteAsync("CREATE VIEW rd_broken AS SELECT id FROM rd_gone");
                await session.ExecuteAsync("DROP TABLE rd_gone");
                Assert.Contains("rd_broken", (await Assert.ThrowsAsync<InvalidOperationException>(() => ScaffoldRunner.RunAsync(Parse("--view", "*"), new StringWriter()))).Message);
                Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse("--view", "*", "--exclude-table", "rd_broken"), new StringWriter()));
                Assert.Equal(0, await ScaffoldRunner.RunAsync(Parse(json1), new StringWriter()));
            }
            Assert.Empty(Directory.GetFiles(Path.Combine(directory, "Readers", "Generated")));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
