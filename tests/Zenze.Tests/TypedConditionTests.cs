using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Providers.MariaDb;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the conditions of the typed columns of the generated maps: values written as the database stores them (enumerations, casts),
/// comparisons with columns of the same type and with expressions, and values of another type refused by the compiler.
/// </summary>
public sealed class TypedConditionTests
{
    /// <summary>
    /// Checks that values of the type of the column are converted by the column: an enumeration becomes its text, also in IN, BETWEEN and the collection methods.
    /// </summary>
    [Fact]
    public void ConvertsTheValuesOfTheColumn()
    {
        FixtureTableMap t = new("t");
        (string sql, var parameters) = new SelectQuery().Select(t.Id).From(t).Where(t.Status.EqualTo(FixtureEnums.Status.Published).AddAnd(t.Id.In(new[] { 1, 2 }))).GetQuery(MySqlDialect.Instance);
        Assert.Equal("SELECT `t`.`id` FROM `template` AS `t` WHERE `t`.`status` = @p0 AND `t`.`id` IN (@p1, @p2)", sql);
        Assert.Equal("published", parameters["@p0"]);

        (string collectionSql, var collectionParameters) = new SelectQuery().Select(t.Id).From(t).Where(new PredicateCollection().AddComparison(t.Status, FixtureEnums.Status.Draft).AddBetween(t.CreatedAt, new DateTime(2026, 1, 1), new DateTime(2026, 2, 1))).GetQuery(MySqlDialect.Instance);
        Assert.Equal("SELECT `t`.`id` FROM `template` AS `t` WHERE `t`.`status` = @p0 AND `t`.`created_at` BETWEEN @p1 AND @p2", collectionSql);
        Assert.Equal("draft", collectionParameters["@p0"]);
        Assert.Throws<ArgumentException>(() => new PredicateCollection().AddComparison(t.Id, new[] { 1 }, Operator.Equals));
    }

    /// <summary>
    /// Checks that a typed column is compared with another column of the same type, with an expression without a type and with a query, written as they are.
    /// </summary>
    [Fact]
    public void ComparesWithColumnsExpressionsAndQueries()
    {
        FixtureTableMap t = new("t");
        SelectQuery idsQuery = new SelectQuery().Select("template_id").From("notes");
        PredicateCollection where = t.Id.EqualTo(t.NameLength).AddAnd(t.CreatedAt.LessThan(SqlExpression.CurrentTimestamp())).AddAnd(t.Id.In(idsQuery));
        Assert.Equal("SELECT * FROM `template` AS `t` WHERE `t`.`id` = `t`.`name_length` AND `t`.`created_at` < CURRENT_TIMESTAMP AND `t`.`id` IN (SELECT `template_id` FROM `notes`)", Sql.GetMySql(new SelectQuery().From(t).Where(where)));
    }

    /// <summary>
    /// Checks that a column with a cast writes its values cast to its type, with the schema of the map when the type belongs to the schema of the table, also in an IN list.
    /// </summary>
    [Fact]
    public void CastsTheValuesOfAColumnWithACast()
    {
        FixtureTableMap t = new("t", "shop");
        ColumnMap<string> mood = new(t, "mood", null, "mood");
        Assert.Equal("SELECT * FROM \"shop\".\"template\" AS \"t\" WHERE \"t\".\"mood\" = CAST(@p0 AS \"shop\".mood) AND \"t\".\"mood\" IN (CAST(@p0 AS \"shop\".mood), CAST(@p1 AS \"shop\".mood))", new SelectQuery().From(t).Where(mood.EqualTo("happy").AddAnd(mood.In(new[] { "happy", "sad" }))).GetQuery(PostgreSqlDialect.Instance).query);
    }

    /// <summary>
    /// Uses the same column metadata across dialects and preserves converted values and NULL in reads and writes
    /// </summary>
    [Fact]
    public void AppliesDatabaseTypeConversionsOnlyWhenRequiredByTheDialect()
    {
        FixtureTableMap table = new(schema: "tenant");
        ColumnMap<string?> state = new(table, "status", value => value?.ToUpperInvariant(), "\"State\"", "shared.types");
        SelectQuery selectQuery = new SelectQuery().Select(state).From(table).Where(state.EqualTo("ready"));
        (string sql, var parameters) = selectQuery.GetQuery(PostgreSqlDialect.Instance);
        Assert.Contains("CAST(@p0 AS \"shared.types\".\"State\")", sql);
        Assert.Equal("READY", parameters["@p0"]);
        Assert.DoesNotContain("CAST(", selectQuery.GetQuery(MySqlDialect.Instance).query);
        Assert.DoesNotContain("CAST(", selectQuery.GetQuery(MariaDbDialect.Instance).query);
        Assert.DoesNotContain("CAST(", selectQuery.GetQuery(SqliteDialect.Instance).query);
        Assert.Contains("CAST(@p0 AS \"shared.types\".\"State\")", new InsertQuery().Into(table).Value(state, "ready").GetQuery(PostgreSqlDialect.Instance).query);
        Assert.Contains("CAST(@p0 AS \"shared.types\".\"State\")", new UpdateQuery().Update(table).Set(state, "ready").WithoutWhere().GetQuery(PostgreSqlDialect.Instance).query);
        Assert.Null(state.GetDbValue(null));
        Assert.DoesNotContain("CAST(", new InsertQuery().Into(table).Value(state, null).GetQuery(PostgreSqlDialect.Instance).query);
        ColumnMap<string> defaultSchemaState = new(new FixtureTableMap(), "status", dbTypeName: "status");
        Assert.Contains("= CAST(@p0 AS status)", new SelectQuery().From(defaultSchemaState.OwningTable).Where(defaultSchemaState.EqualTo("ready")).GetQuery(PostgreSqlDialect.Instance).query);
        Assert.Contains("CAST(@p0 AS TEXT)", new SelectQuery().Select(SqlExpression.Cast(SqlExpression.Value("ready"), "TEXT")).GetQuery(SqliteDialect.Instance).query);
    }

    /// <summary>
    /// Checks that a simple CASE on a typed column converts the values of its branches, and As&lt;T&gt;() of the same type keeps the conversion of the column.
    /// </summary>
    [Fact]
    public void ConvertsTheValuesOfCaseAndAs()
    {
        FixtureTableMap t = new("t");
        (string sql, var parameters) = new SelectQuery().Select(SqlExpression.Case(t.Status).When(FixtureEnums.Status.Published, 1).Else(0).As("p")).From(t).Where(t.Status.As<FixtureEnums.Status>().EqualTo(FixtureEnums.Status.Draft)).GetQuery(MySqlDialect.Instance);
        Assert.Equal("SELECT CASE `t`.`status` WHEN @p0 THEN @p1 ELSE @p2 END AS `p` FROM `template` AS `t` WHERE `t`.`status` = @p3", sql);
        Assert.Equal(("published", "draft"), (parameters["@p0"], parameters["@p3"]));
    }

    /// <summary>
    /// Checks that a nullable column is compared with values and columns of its type without nullability, and set to them; NULL values get a parameter each;
    /// a column typed as object takes values of any type.
    /// </summary>
    [Fact]
    public void MixesNullableAndNotNullableColumns()
    {
        FixtureTableMap t = new("t");
        ColumnMap<int?> parent = new(t, "parent_id");
        ColumnMap<object> untypedId = new(t, "id");
        PredicateCollection where = parent.In(new[] { 1, 2 }).AddAnd(parent.EqualTo(t.Id)).AddAnd(t.Id.EqualTo(parent)).AddAnd(new PredicateCollection().AddComparison(parent, new List<int> { 3 }, Operator.In));
        Assert.Equal("SELECT * FROM `template` AS `t` WHERE `t`.`parent_id` IN (@p0, @p1) AND `t`.`parent_id` = `t`.`id` AND `t`.`id` = `t`.`parent_id` AND `t`.`parent_id` IN (@p2)", Sql.GetMySql(new SelectQuery().From(t).Where(where)));
        Assert.Equal("UPDATE `template` AS `t` SET `parent_id` = `t`.`id`, `id` = @p0 WHERE `t`.`id` = @p1", Sql.GetMySql(new UpdateQuery().Update(t).Set(parent, t.Id).Set(untypedId, 5).Where(t.Id.EqualTo(9))));

        FixtureTableMap plain = new();
        Assert.Equal("INSERT INTO `template` (`notes`, `name`) VALUES (@p0, @p1)", Sql.GetMySql(new InsertQuery().Into(plain).Value(plain.Notes, null).Values(("name", null))));
    }

    /// <summary>
    /// Checks that a value of another type on a typed column is a compile error, in the column methods and in the collection methods; an untyped column accepts it.
    /// </summary>
    [Fact]
    public void RefusesValuesOfAnotherTypeAtCompileTime()
    {
        Assert.Empty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var where = t.Id.EqualTo(5).AddAnd(t.Name.Like(\"a%\")).AddAnd(t.Status.NotEqualTo(FixtureEnums.Status.Draft)).AddAnd(SqlExpression.Column(\"x\").EqualTo(\"any\"));"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var where = t.Id.EqualTo(\"abc\");"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var where = t.Status.EqualTo(\"published\");"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var where = new PredicateCollection().AddComparison(t.CreatedAt, \"2026-01-01\");"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var where = t.Id.In(new[] { \"a\" });"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var where = t.Id.EqualTo(t.Name);"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var value = SqlExpression.Case(t.Status).When(\"nope\", 1);"));
        Assert.Empty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var where = t.Notes.EqualTo(null).AddAnd(new PredicateCollection().AddComparison(t.Notes, null));"));
    }

    /// <summary>
    /// Checks that only conditions can be added to a collection of predicates: a nested collection is accepted,
    /// while an expression, a column or a query that is not a condition is a compile error.
    /// </summary>
    [Fact]
    public void AcceptsOnlyPredicatesInACollection()
    {
        Assert.Empty(GetCompileErrors("var where = new PredicateCollection().Add(new PredicateCollection()).AddAnd(new PredicateCollection()).AddOr(new PredicateCollection());"));
        Assert.NotEmpty(GetCompileErrors("var where = new PredicateCollection().Add(SqlExpression.Raw(\"x\"));"));
        Assert.NotEmpty(GetCompileErrors("var where = new PredicateCollection().AddAnd(SqlExpression.Column(\"a\"));"));
        Assert.NotEmpty(GetCompileErrors("var where = new PredicateCollection().AddOr(new SelectQuery());"));
        Assert.Equal("SELECT * FROM `t` WHERE `a` = @p0 AND 1 = 1", Sql.GetMySql(new SelectQuery().From("t").Where(new PredicateCollection().AddComparison("a", 1).Add(new AlwaysTruePredicate()))));
    }

    /// <summary>
    /// Checks that the arguments of functions, aggregates, operations, CASE and windows are expressions: a collection, a table or a query is a compile error,
    /// and a query is accepted wrapped by Subquery.
    /// </summary>
    [Fact]
    public void AcceptsOnlyExpressionsAsArguments()
    {
        string pre = "var pc = new PredicateCollection(); var q = new SelectQuery(); var t = new FixtureTableMap(\"t\"); ";
        string[] refused =
        [
            "var x = SqlExpression.Lower(pc);",
            "var x = SqlExpression.Sum(pc);",
            "var x = SqlExpression.Length(t);",
            "var x = SqlExpression.Min(q);",
            "var x = SqlExpression.Cast(pc, \"INT\");",
            "var x = SqlExpression.Func(\"F\", pc);",
            "var x = SqlWindow.PartitionBy(pc, t);",
            "var x = SqlWindow.OrderBy(pc);",
            "var x = SqlExpression.Case(pc);",
            "var x = new FunctionExpression(\"F\", [pc, t, q]);",
            "var x = new ArithmeticExpression(pc, ArithmeticOperator.Add, t);"
        ];
        foreach (string statement in refused)
        {
            Assert.NotEmpty(GetCompileErrors(pre + statement));
        }

        Assert.Empty(GetCompileErrors(pre + "var x = SqlExpression.Min(SqlExpression.Subquery(q)); var y = SqlExpression.Func(\"COALESCE\", SqlExpression.Subquery(q), SqlExpression.Value(0)); var z = SqlExpression.Lower(t.Name);"));
    }

    /// <summary>
    /// Checks that in the arithmetic of untyped operands a string is a column, a number is a parameter and an expression is written as it is: a value of another type,
    /// or an object that could be either, is a compile error, so that the same text never changes meaning with its static type.
    /// </summary>
    [Fact]
    public void ArithmeticTakesColumnsExpressionsAndNumbersButNotObjects()
    {
        Assert.Empty(GetCompileErrors("int? n = 3; var a = SqlExpression.Add(\"n\", 1); var b = SqlExpression.Add(\"n\", \"m\"); var c = SqlExpression.Add(\"n\", SqlExpression.Column(\"m\")); var d = SqlExpression.Subtract(SqlExpression.Sum(\"n\"), 2.5m); var e = SqlExpression.Multiply(\"n\", n);"));
        Assert.NotEmpty(GetCompileErrors("object o = \"x\"; var a = SqlExpression.Add(\"n\", o);"));
        Assert.NotEmpty(GetCompileErrors("var a = SqlExpression.Add(\"n\", new System.DateTime(2026, 1, 1));"));
        Assert.NotEmpty(GetCompileErrors("var a = SqlExpression.Multiply(SqlExpression.Sum(\"n\"), true);"));
    }

    /// <summary>
    /// Checks that a join on two typed columns compiles only when they have the same .NET type, also when one is nullable, while a column without a type joins any other
    /// </summary>
    [Fact]
    public void JoinOnTwoColumnsRequiresTheSameType()
    {
        string pre = "var q = new SelectQuery(); var t = new FixtureTableMap(\"t\"); var n = new ColumnMap<int?>(t, \"parent_id\"); var l = new ColumnMap<long>(t, \"total\"); ColumnMapBase c = t.Id; ";
        string[] accepted =
        [
            "t.Id, t.NameLength",
            "n, t.Id",
            "t.Id, n",
            "n, n",
            "t.Name, t.Name",
            "t.Status, t.Status",
            "t.Id, SqlExpression.Column(\"u.id\")",
            "SqlExpression.Column(\"u.id\"), c",
            "\"id\", c",
            "c, \"u.id\""
        ];
        string[] refused =
        [
            "t.Id, t.Name",
            "t.Id, l",
            "n, l",
            "t.Status, t.Name",
            "t.CreatedAt, t.Id",
            "c, t.Id",
            "c, c"
        ];
        foreach (string method in new[] { "InnerJoin", "LeftJoin", "RightJoin", "FullJoin" })
        {
            foreach (string columns in accepted)
            {
                Assert.Empty(GetCompileErrors($"{pre}q.{method}(t, {columns});"));
                Assert.Empty(GetCompileErrors($"{pre}q.{method}((\"t\", null), {columns});"));
            }
            foreach (string columns in refused)
            {
                Assert.NotEmpty(GetCompileErrors($"{pre}q.{method}(t, {columns});"));
                Assert.NotEmpty(GetCompileErrors($"{pre}q.{method}((\"t\", null), {columns});"));
            }
        }
        Assert.NotEmpty(GetCompileErrors($"{pre}q.Join(JoinType.Inner, t, t.Id, t.Name);"));
    }

    /// <summary>
    /// Compiles a statement against Zenze and the templates, and returns its errors
    /// </summary>
    /// <param name="statement">The statement, in a method body</param>
    /// <returns>The compile errors</returns>
    private static Diagnostic[] GetCompileErrors(string statement)
    {
        string code = $"using Zenze.Queries.Clauses; using Zenze.Queries.Modifiers; using Zenze.Queries.Sessions; using Zenze.Queries.Statements; using Zenze.Queries.Expressions; using Zenze.Queries.Mapping; using Zenze.Queries.Predicates; using Zenze.TestFixtures;\npublic static class Probe {{ public static void Run() {{ {statement} }} }}";
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText(code)],
            trustedAssemblies.Append(typeof(FixtureTableMap).Assembly.Location).Append(typeof(SelectQuery).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        return [.. compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];
    }
}
