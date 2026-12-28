using System;
using System.Globalization;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Queries.Expressions;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs queries prepared on the server and not prepared, the same on every database: by the choice of the query, by the choice of the session and in a batch
/// </summary>
public static class PrepareScenario
{
    /// <summary>
    /// Reads values with prepared and not prepared commands and checks them; where the database counts the prepared statements, checks that only the prepared ones are prepared
    /// </summary>
    /// <param name="session">The session</param>
    /// <param name="countPrepares">Reads how many statements the connection of the session has prepared so far, or null where the database does not say</param>
    /// <returns>The task</returns>
    public static async Task RunAsync(QuerySession session, Func<QuerySession, Task<long>>? countPrepares = null)
    {
        //leggo la base del contatore prima delle query, sulla stessa connessione della sessione
        long before = countPrepares is null ? 0 : await countPrepares(session);

        //una query non preparata e una preparata per sua scelta, con la sessione che non prepara
        Assert.Equal(42L, await session.GetScalarAsync<long>(new SelectQuery().Select(SqlExpression.Add(SqlExpression.Value(41), SqlExpression.Value(1)))));
        Assert.Equal(43L, await session.GetScalarAsync<long>(new SelectQuery().Select(SqlExpression.Add(SqlExpression.Value(42), SqlExpression.Value(1))).SetPrepared(true)));
        Assert.Equal(44L, await session.GetRowAsync<long>(new SelectQuery().Select(SqlExpression.Subtract(SqlExpression.Value(45), SqlExpression.Value(1))).SetPrepared(true)));
        Assert.False(session.PrepareCommands);

        //con la sessione che prepara, anche il testo scritto a mano
        session.PrepareCommands = true;
        Assert.Equal(1L, await session.GetScalarAsync<long>("SELECT 1"));
        session.PrepareCommands = false;

        //il testo scritto a mano preparato per scelta della chiamata, con la sessione che non prepara
        Assert.Equal(2L, await session.GetScalarAsync<long>("SELECT 2", new CommandOptions { Prepare = true }));
        long expected = 4;

        //un batch preparato per sua scelta, dove il driver lo esegue in un giro solo
        if (session.CanBatch)
        {
            IQuery[] queries = [new SelectQuery().Select(SqlExpression.Value(5)), new SelectQuery().Select(SqlExpression.Multiply(SqlExpression.Value(3), SqlExpression.Value(2)))];
            await using (DbBatchReader batchReader = await session.GetBatchReaderAsync(queries, new BatchOptions { Prepare = true }))
            {
                Assert.True(await batchReader.Reader.ReadAsync());
                Assert.Equal(5L, Convert.ToInt64(batchReader.Reader.GetValue(0), CultureInfo.InvariantCulture));
                Assert.True(await batchReader.Reader.NextResultAsync());
                Assert.True(await batchReader.Reader.ReadAsync());
                Assert.Equal(6L, Convert.ToInt64(batchReader.Reader.GetValue(0), CultureInfo.InvariantCulture));
            }
            expected += 2;
        }

        //le sole preparate sono quelle chieste, ognuna con un testo diverso perché il driver può riusare quelle già preparate: quattro comandi e i due del batch
        if (countPrepares is not null) Assert.Equal(expected, await countPrepares(session) - before);
    }

    /// <summary>
    /// Reads how many statements the connection of the session has prepared so far, on MySQL and MariaDB
    /// </summary>
    /// <param name="session">The session</param>
    /// <returns>The number of statements prepared</returns>
    public static async Task<long> CountMySqlPreparesAsync(QuerySession session) => Convert.ToInt64((await session.GetRowsAsync("SHOW SESSION STATUS LIKE 'Com_stmt_prepare'", reader => reader.GetValue(1)))[0], CultureInfo.InvariantCulture);
}
