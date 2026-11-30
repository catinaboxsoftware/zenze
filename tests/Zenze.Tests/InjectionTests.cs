using System;
using System.Linq;
using Xunit;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Queries;
using Zenze.Queries.Dialects;
using Zenze.Queries.Expressions;
using Zenze.Queries.Indexes;
using Zenze.Queries.Predicates;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the queries from SQL injection in the four dialects: values go to the parameters and never to the text, names are quoted with their quote doubled,
/// literals are escaped, names of functions and types are validated, comments cannot be closed by their text, and the raw methods write what they are given.
/// </summary>
public sealed class InjectionTests
{
    /// <summary>
    /// The dialects of the providers, each with its own quotes and escapes
    /// </summary>
    public static readonly TheoryData<SqlDialectBase> Dialects = new() { MySqlDialect.Instance, MariaDbDialect.Instance, PostgreSqlDialect.Instance, SqliteDialect.Instance };

    /// <summary>
    /// Texts that try to close a string, a name or a comment and to add a statement; none contains a dot, which separates the parts of a qualified name
    /// </summary>
    private static readonly string[] _payloads =
    [
        "'; DROP TABLE users; --",
        "\\'; DROP TABLE users; --",
        "\" OR \"1\"=\"1",
        "` OR `1`=`1",
        "x') OR ('1'='1",
        "*/ DROP TABLE users; /*"
    ];

    /// <summary>
    /// Gets the character that the dialect uses to quote the names
    /// </summary>
    private static char GetQuote(SqlDialectBase dialect) => dialect.WrapColumnName("x")[0];

    /// <summary>
    /// A hostile value used in conditions, patterns, ranges, lists, CASE, INSERT and UPDATE is a parameter: the text of the query never contains it.
    /// </summary>
    /// <param name="dialect">The dialect of the query</param>
    [Theory]
    [MemberData(nameof(Dialects))]
    public void ValuesAreNeverWrittenInTheText(SqlDialectBase dialect)
    {
        foreach (string payload in _payloads)
        {
            SelectQuery selectQuery = new SelectQuery()
                .Select(SqlExpression.Case().When("a", payload, payload + "r").Else(payload + "e"))
                .From("t")
                .Where(new PredicateCollection()
                    .AddComparison("a", payload)
                    .AddLike("b", payload)
                    .AddBetween("c", payload, payload + "2")
                    .AddComparison("d", new[] { payload, "x" }, Operator.In));
            InsertQuery insertQuery = new InsertQuery().Into("t").Values(("a", payload));
            UpdateQuery updateQuery = new UpdateQuery().Update("t").Set("a", payload).Where(new PredicateCollection().AddComparison("b", payload));
            DeleteQuery deleteQuery = new DeleteQuery().From("t").Where(new PredicateCollection().AddComparison("b", payload));
            foreach (IQuery query in new IQuery[] { selectQuery, insertQuery, updateQuery, deleteQuery })
            {
                (string sql, var parameters) = query.GetQuery(dialect);
                Assert.DoesNotContain(payload, sql);
                Assert.DoesNotContain("DROP TABLE", sql);
                Assert.Contains(payload, parameters.Values);
            }
        }
    }

    /// <summary>
    /// A hostile name of column, table or alias is quoted as a whole, with the quote characters in it doubled, so it cannot end the quoted name.
    /// </summary>
    /// <param name="dialect">The dialect of the query</param>
    [Theory]
    [MemberData(nameof(Dialects))]
    public void NamesAreQuotedWithTheirQuoteDoubled(SqlDialectBase dialect)
    {
        char quote = GetQuote(dialect);
        foreach (string payload in _payloads)
        {
            string quoted = $"{quote}{payload.Replace(quote.ToString(), $"{quote}{quote}")}{quote}";
            Assert.Equal($"SELECT {quoted} FROM {quote}t{quote}", new SelectQuery().Select(payload).From("t").GetQuery(dialect).query);
            Assert.Equal($"SELECT {quote}a{quote} FROM {quoted}", new SelectQuery().Select("a").From(payload).GetQuery(dialect).query);
            Assert.Contains($" AS {quoted}", new SelectQuery().Select(("a", payload)).From("t").GetQuery(dialect).query);
            Assert.Contains($"{quote}t{quote} AS {quoted}", new SelectQuery().Select("a").From("t", payload).GetQuery(dialect).query);
            Assert.Contains($"JOIN {quoted} ON", new SelectQuery().From("t").InnerJoin((payload, null), "id", "t.id").GetQuery(dialect).query);
            Assert.DoesNotContain("DROP TABLE users; --", new SelectQuery().Select(payload).From("t").Where(new PredicateCollection().AddIsNull(payload)).GetQuery(dialect).query.Replace(quoted, ""));
        }
    }

    /// <summary>
    /// A literal written by <c>WrapValue</c> doubles the quote, and in MySQL and MariaDB also the backslash, which escapes the next character there; the escape character of a LIKE is a literal too.
    /// </summary>
    /// <param name="dialect">The dialect of the query</param>
    [Theory]
    [MemberData(nameof(Dialects))]
    public void LiteralsAreEscapedAsTheDialectNeeds(SqlDialectBase dialect)
    {
        bool hasBackslashEscapes = dialect.HasBackslashEscapes;
        foreach (string payload in _payloads)
        {
            string expected = $"'{(hasBackslashEscapes ? payload.Replace("\\", "\\\\") : payload).Replace("'", "''")}'";
            Assert.Equal(expected, dialect.WrapValue(payload));
        }

        string quoteEscape = new SelectQuery().From("t").Where(new PredicateCollection().AddLike("a", "x%", '\'')).GetQuery(dialect).query;
        Assert.EndsWith(" ESCAPE ''''", quoteEscape);
        string backslashEscape = new SelectQuery().From("t").Where(new PredicateCollection().AddLike("a", "x%", '\\')).GetQuery(dialect).query;
        Assert.EndsWith(hasBackslashEscapes ? " ESCAPE '\\\\'" : " ESCAPE '\\'", backslashEscape);
    }

    /// <summary>
    /// A name of function, aggregate, window function or type that is not a plain name is refused, and so is a variable of SET_VAR; its value is quoted.
    /// </summary>
    [Fact]
    public void NamesOfFunctionsAndTypesAreValidated()
    {
        string[] hostileNames = ["COUNT(*); DROP TABLE users; --", "f) --", "a b", "a'b", ""];
        foreach (string name in hostileNames)
        {
            Assert.ThrowsAny<ArgumentException>(() => SqlExpression.Func(name, "a"));
            Assert.ThrowsAny<ArgumentException>(() => SqlExpression.Aggregate(name, "a"));
            Assert.ThrowsAny<ArgumentException>(() => SqlExpression.WindowFunction(name, SqlWindow.OrderBy("a")));
            Assert.ThrowsAny<ArgumentException>(() => OptimizerHint.SetVar(name, "1"));
        }

        Assert.ThrowsAny<ArgumentException>(() => SqlExpression.Cast("a", "INT); DROP TABLE users; --"));
        Assert.ThrowsAny<ArgumentException>(() => SqlExpression.Cast("a", "INT) --"));
        Assert.Equal("/*+ SET_VAR(sort_buffer_size='1''; DROP TABLE users; --') */", Sql.GetMySql(new SelectQuery().Select("a").From("t").AddHint(OptimizerHint.SetVar("sort_buffer_size", "1'; DROP TABLE users; --")))["SELECT ".Length..].Split(" `a`")[0]);
    }

    /// <summary>
    /// The names of the tables and of the indexes in the hints are quoted with their quote doubled.
    /// </summary>
    [Fact]
    public void NamesInHintsAreQuoted()
    {
        TestTableMap users = new("users", "u");
        Assert.Equal("/*+ INDEX(`u` `i``; DROP TABLE users; --`) */", Sql.GetMySql(new SelectQuery().Select("a").From("t").AddHint(OptimizerHint.Index(users, "i`; DROP TABLE users; --")))["SELECT ".Length..].Split(" `a`")[0]);
        Assert.Equal("SELECT * FROM `t` FORCE INDEX (`i``; DROP TABLE users; --`)", Sql.GetMySql(new SelectQuery().From("t", null, IndexHint.Force("i`; DROP TABLE users; --"))));
    }

    /// <summary>
    /// The text of a tag can neither close the comment of the tag nor open another one inside it, which PostgreSQL would nest.
    /// </summary>
    /// <param name="dialect">The dialect of the query</param>
    [Theory]
    [MemberData(nameof(Dialects))]
    public void TagsCannotCloseOrNestTheirComment(SqlDialectBase dialect)
    {
        string sql = new SelectQuery().Select("a").From("t").AddTag("*/ DROP TABLE users; /* x */ /*+ HINT */").GetQuery(dialect).query;
        string comment = sql[..(sql.IndexOf(" */ SELECT", StringComparison.Ordinal) + " */".Length)];
        Assert.StartsWith("/* ", comment);
        Assert.Equal(1, comment.Split("/*").Length - 1);
        Assert.Equal(1, comment.Split("*/").Length - 1);
        Assert.DoesNotContain("/*+", comment);
    }

    /// <summary>
    /// The raw methods write the text they are given as it is: they are for text written by the developer, never for input of a user.
    /// </summary>
    [Fact]
    public void RawMethodsWriteWhatTheyAreGiven()
    {
        const string text = "1 = 1; DROP TABLE users";
        SelectQuery query = new SelectQuery().SelectRaw(text).From("t").Where(new PredicateCollection().AddRaw(text)).GroupByRaw(text).OrderByRaw(text);
        string sql = Sql.GetMySql(query);
        Assert.Equal(4, sql.Split(text).Length - 1);
        Assert.Equal(text, Sql.GetMySql(new SelectQuery().Select(SqlExpression.Raw(text)).From("t"))["SELECT ".Length..^" FROM `t`".Length]);
    }
}
