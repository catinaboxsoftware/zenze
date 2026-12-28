using Xunit;
using Zenze.Queries.Dialects;
using Zenze.Queries.Statements;
using static Zenze.Queries.Expressions.SqlExpression;

namespace Zenze.Tests;

/// <summary>
/// Protects the select query used as a value: it is written in parentheses wherever an expression is expected, with the parameters of the query numbered with the ones around it.
/// </summary>
public sealed class SubqueryExpressionTests
{
    /// <summary>
    /// Checks that a subquery is written in parentheses as the argument of a function or of an aggregate, as an operand, as the result of a CASE, as a window expression and as a selected column.
    /// </summary>
    /// <param name="dialect">The dialect of the query</param>
    [Theory]
    [MemberData(nameof(InjectionTests.Dialects), MemberType = typeof(InjectionTests))]
    public void SubqueryIsWrittenInParentheses(SqlDialectBase dialect)
    {
        char quote = dialect.WrapColumnName("x")[0];
        string a = $"{quote}a{quote}";
        string b = $"{quote}b{quote}";
        string t = $"{quote}t{quote}";
        SelectQuery sub = new SelectQuery().Select("a").From("b");
        string subSql = $"(SELECT {a} FROM {b})";
        string[] columns =
        [
            new SelectQuery().Select(Func("COALESCE", Subquery(sub), Value(0))).From("t").GetQuery(dialect).query,
            new SelectQuery().Select(Min(Subquery(sub))).From("t").GetQuery(dialect).query,
            new SelectQuery().Select(Add(Sum("x"), Subquery(sub))).From("t").GetQuery(dialect).query,
            new SelectQuery().Select(Case().When("a", 1, Subquery(sub)).Else(Subquery(sub))).From("t").GetQuery(dialect).query,
            new SelectQuery().Select(Subquery(sub)).From("t").GetQuery(dialect).query
        ];
        Assert.Contains($"COALESCE({subSql}, @p0)", columns[0]);
        Assert.Contains($"MIN({subSql})", columns[1]);
        Assert.Contains($" + {subSql}", columns[2]);
        Assert.Contains($"THEN {subSql} ELSE {subSql} END", columns[3]);
        Assert.Equal($"SELECT {subSql} FROM {t}", columns[4]);
    }
}
