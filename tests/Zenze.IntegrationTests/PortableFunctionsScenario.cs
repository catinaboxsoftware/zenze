using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;

namespace Zenze.IntegrationTests;

/// <summary>
/// Runs on real providers the parts of a date, the casts to portable types and the LIKE on escaped text, which must give the same results on the same data
/// </summary>
public static class PortableFunctionsScenario
{
    /// <summary>
    /// Creates a table, writes a few rows and checks that the date parts and the casts give the same results on every database
    /// </summary>
    /// <param name="session">The real provider session</param>
    /// <param name="timestampType">The name the database gives to the type of a date and time (e.g. DATETIME, timestamp)</param>
    /// <returns>The completion task</returns>
    public static async Task RunAsync(QuerySession session, string timestampType)
    {
        await session.ExecuteAsync("DROP TABLE IF EXISTS portable_probe");
        await session.ExecuteAsync($"CREATE TABLE portable_probe (id INT NOT NULL PRIMARY KEY, label VARCHAR(40) NOT NULL, code VARCHAR(10) NOT NULL, amount INT NOT NULL, moment {timestampType} NOT NULL)");
        try
        {
            await session.ExecuteAsync(new InsertQuery().Into("portable_probe").Values(("id", 1), ("label", "Anna Rossi"), ("code", "42"), ("amount", 7), ("moment", new DateTime(2026, 3, 4, 5, 6, 7))));
            await session.ExecuteAsync(new InsertQuery().Into("portable_probe").Values(("id", 2), ("label", "ÈRICA Verdi"), ("code", "7"), ("amount", 12), ("moment", new DateTime(2025, 12, 31, 23, 59, 58))));
            await session.ExecuteAsync(new InsertQuery().Into("portable_probe").Values(("id", 3), ("label", "100% Vero_"), ("code", "0"), ("amount", 3), ("moment", new DateTime(2024, 1, 1, 0, 0, 0))));

            //leggo le parti della data e della data e ora di due righe
            SelectQuery partsQuery = new SelectQuery().Select(SqlExpression.Year("p.moment"), SqlExpression.Month("p.moment"), SqlExpression.Day("p.moment"), SqlExpression.Hour("p.moment"), SqlExpression.Minute("p.moment"), SqlExpression.Second("p.moment")).From("portable_probe", "p").OrderBy("p.id");
            List<long[]> parts = await session.GetRowsAsync(partsQuery, reader => Enumerable.Range(0, 6).Select(index => Convert.ToInt64(reader.GetValue(index))).ToArray());
            Assert.Equal(new long[] { 2026, 3, 4, 5, 6, 7 }, parts[0]);
            Assert.Equal(new long[] { 2025, 12, 31, 23, 59, 58 }, parts[1]);
            Assert.Equal(new long[] { 2024, 1, 1, 0, 0, 0 }, parts[2]);

            //converto a testo, intero, decimale, data e data e ora
            SelectQuery castQuery = new SelectQuery().Select(SqlExpression.Cast("p.amount", SqlDataType.Text), SqlExpression.Cast("p.code", SqlDataType.Integer), SqlExpression.Cast("p.amount", SqlDataType.Decimal), SqlExpression.Cast("p.moment", SqlDataType.Date), SqlExpression.Cast("p.moment", SqlDataType.DateTime)).From("portable_probe", "p").Where(new PredicateCollection().AddComparison("p.id", 1));
            List<object?[]> casts = await session.GetRowsAsync<object?[]>(castQuery, reader => Enumerable.Range(0, 5).Select(index => reader.GetValue(index)).ToArray());
            Assert.Equal("7", Convert.ToString(casts[0][0]));
            Assert.Equal(42L, Convert.ToInt64(casts[0][1]));
            Assert.Equal(7m, Convert.ToDecimal(casts[0][2]));
            //PostgreSQL restituisce una data come DateOnly, gli altri come data e ora o testo
            DateTime castDate = casts[0][3] is DateOnly dateOnly ? dateOnly.ToDateTime(TimeOnly.MinValue) : Convert.ToDateTime(casts[0][3]);
            Assert.Equal(new DateTime(2026, 3, 4), castDate.Date);
            Assert.Equal(new DateTime(2026, 3, 4, 5, 6, 7), Convert.ToDateTime(casts[0][4]));

            //cerco come testo i caratteri jolly di tutti i database, compresa la parentesi quadra
            await session.ExecuteAsync(new InsertQuery().Into("portable_probe").Values(("id", 4), ("label", "x 5%_[ab] y"), ("code", "1"), ("amount", 1), ("moment", new DateTime(2024, 1, 1))).NextRow().Values(("id", 5), ("label", "x 51za y"), ("code", "1"), ("amount", 1), ("moment", new DateTime(2024, 1, 1))));
            SelectQuery likeQuery = new SelectQuery().Select("p.id").From("portable_probe", "p").Where(new PredicateCollection().AddLike("p.label", $"%{LikePattern.Escape("5%_[ab]", '\\')}%", '\\'));
            Assert.Equal(new[] { 4L }, await session.GetRowsAsync(likeQuery, reader => Convert.ToInt64(reader.GetValue(0))));
        }
        finally
        {
            await session.ExecuteAsync("DROP TABLE portable_probe");
        }
    }
}
