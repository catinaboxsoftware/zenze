using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs the same attempts of SQL injection on a real database: hostile texts used as values, names, aliases and tags must be stored and read back as they are,
/// and the table must be still there with the rows that were written.
/// </summary>
public static class InjectionScenario
{
    /// <summary>
    /// Holds the texts that try to close a string, a name or a comment and to add a statement, short enough to be a name in every database
    /// </summary>
    private static readonly string[] _payloads =
    [
        "'; DROP TABLE injection_items; --",
        "\\'; DROP TABLE injection_items; --",
        "\" OR \"1\"=\"1",
        "` OR `1`=`1",
        "x') OR ('1'='1",
        "*/ ; DROP TABLE injection_items; /*"
    ];

    /// <summary>
    /// Writes, reads, updates and names things with each hostile text, and checks that the table and its rows are intact
    /// </summary>
    /// <param name="session">The session on the database to try</param>
    public static async Task RunAsync(QuerySession session)
    {
        await session.ExecuteAsync("DROP TABLE IF EXISTS injection_items");
        await session.ExecuteAsync("CREATE TABLE injection_items (id INTEGER PRIMARY KEY, name VARCHAR(100) NOT NULL)");
        for (int i = 0; i < _payloads.Length; i++)
        {
            string payload = _payloads[i];
            int id = i + 1;
            PredicateCollection byName = new PredicateCollection().AddComparison("name", payload);

            //scrivo il testo ostile come valore e lo rileggo identico, anche con IN e dopo un UPDATE
            await session.ExecuteAsync(new InsertQuery().Into("injection_items").Values(("id", id), ("name", payload)));
            Assert.Equal(payload, await session.GetScalarAsync<string>(new SelectQuery().Select("name").From("injection_items").Where(byName)));
            Assert.Equal(id, await session.GetScalarAsync<int>(new SelectQuery().Select("id").From("injection_items").Where(new PredicateCollection().AddComparison("name", new[] { payload, "none" }, Operator.In))));
            await session.ExecuteAsync(new UpdateQuery().Update("injection_items").Set("name", payload + "!").Where(new PredicateCollection().AddComparison("id", id)));
            Assert.Equal(payload + "!", await session.GetScalarAsync<string>(new SelectQuery().Select("name").From("injection_items").Where(new PredicateCollection().AddComparison("id", id))));

            //uso il testo ostile come alias di colonna, come alias di tabella e come tag: la query gira e il nome torna identico
            Assert.Equal(payload, (await session.GetRowsAsync(new SelectQuery().Select(("name", payload)).From("injection_items").Where(new PredicateCollection().AddComparison("id", id)), reader => reader.GetName(0))).Single());
            Assert.Equal(payload + "!", (await session.GetRowsAsync(new SelectQuery().Select($"{payload}.name").From("injection_items", payload).Where(new PredicateCollection().AddComparison("id", id)), reader => reader.GetString(0))).Single());
            Assert.Equal(payload + "!", await session.GetScalarAsync<string>(new SelectQuery().AddTag(payload).Select("name").From("injection_items").Where(new PredicateCollection().AddComparison("id", id))));
        }

        Assert.Equal(_payloads.Length, await session.GetScalarAsync<int>("SELECT COUNT(*) FROM injection_items"));
        await session.ExecuteAsync("DROP TABLE injection_items");
    }
}
