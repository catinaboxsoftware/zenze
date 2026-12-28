using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;
using Zenze.Queries.Statements;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the typed writes and the typed expressions: Set, Value and Rows on the typed columns convert their values and refuse other types at compile time,
/// and As&lt;T&gt;() gives an expression the type its conditions check.
/// </summary>
public sealed class TypedWriteTests
{
    /// <summary>
    /// Checks that set, Value and Rows write the values of the typed columns as the database stores them, also null and expressions.
    /// </summary>
    [Fact]
    public void WritesTheValuesOfTheTypedColumns()
    {
        FixtureTableMap t = new("t");
        (string updateSql, var updateParameters) = new UpdateQuery().Update(t).Set(t.Status, FixtureEnums.Status.Published).Set(t.Notes, null).Set(t.UpdatedAt, SqlExpression.CurrentTimestamp()).Where(t.Id.EqualTo(1)).GetQuery(MySqlDialect.Instance);
        Assert.Equal("UPDATE `template` AS `t` SET `status` = @p0, `notes` = @p1, `updated_at` = CURRENT_TIMESTAMP WHERE `t`.`id` = @p2", updateSql);
        Assert.Equal(("published", null), (updateParameters["@p0"], updateParameters["@p1"]));

        FixtureTableMap plain = new();
        (string insertSql, var insertParameters) = new InsertQuery().Into(plain).Value(plain.Name, "a").Value(plain.Status, FixtureEnums.Status.Draft).Value(plain.CreatedAt, SqlExpression.CurrentTimestamp()).GetQuery(MySqlDialect.Instance);
        Assert.Equal("INSERT INTO `template` (`name`, `status`, `created_at`) VALUES (@p0, @p1, CURRENT_TIMESTAMP)", insertSql);
        Assert.Equal("draft", insertParameters["@p1"]);

        (string rowsSql, var rowsParameters) = new InsertQuery().Into(plain).Rows(new[] { ("x", FixtureEnums.Status.Draft), ("y", FixtureEnums.Status.Published) }, (row, item) => row.Value(plain.Name, item.Item1).Value(plain.Status, item.Item2)).GetQuery(MySqlDialect.Instance);
        Assert.Equal("INSERT INTO `template` (`name`, `status`) VALUES (@p0, @p1), (@p2, @p3)", rowsSql);
        Assert.Equal("published", rowsParameters["@p3"]);
    }

    /// <summary>
    /// Checks that the conflict handling accepts mapped columns and writes only their names, as it does with columns by name; an update without columns is refused, a column that does not exist is a compile error,
    /// and a call without columns still compiles.
    /// </summary>
    [Fact]
    public void WritesTheConflictOnMappedColumns()
    {
        FixtureTableMap t = new("t");
        InsertQuery Create() => new InsertQuery().Into(t).Value(t.Name, "a").Value(t.Notes, "b");
        Assert.Equal("INSERT INTO \"template\" (\"name\", \"notes\") VALUES (@p0, @p1) ON CONFLICT (\"name\") DO UPDATE SET \"notes\" = EXCLUDED.\"notes\", \"status\" = EXCLUDED.\"status\"", Sql.GetAnsiSql(Create().OnConflictUpdate([t.Name], t.Notes, t.Status)));
        Assert.EndsWith("AS `new` ON DUPLICATE KEY UPDATE `notes` = `new`.`notes`", Sql.GetMySql(Create().OnConflictUpdate([t.Name], t.Notes)));
        Assert.EndsWith("ON CONFLICT (\"id\", \"name\") DO NOTHING", Sql.GetAnsiSql(Create().OnConflictIgnore(t.Id, t.Name)));
        Assert.EndsWith("ON CONFLICT DO NOTHING", Sql.GetAnsiSql(Create().OnConflictIgnore()));
        Assert.Equal(Sql.GetAnsiSql(Create().OnConflictUpdate(["name"], "notes")), Sql.GetAnsiSql(Create().OnConflictUpdate(keyColumns: [t.Name], updateColumns: [t.Notes])));

        Assert.Throws<ArgumentException>(() => Create().OnConflictUpdate([t.Name], Array.Empty<ColumnMapBase>()));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(); var insert = new InsertQuery().Into(t).Value(t.Name, \"a\").OnConflictUpdate([t.Name], t.Missing);"));
        Assert.Empty(GetCompileErrors("FixtureTableMap t = new(); var insert = new InsertQuery().Into(t).Value(t.Name, \"a\").OnConflictUpdate([\"name\"], \"notes\");"));
    }

    /// <summary>
    /// Checks that As&lt;T&gt;() gives a column or an expression a type: its conditions accept values of that type, written as they are.
    /// </summary>
    [Fact]
    public void TypesAnExpressionWithAs()
    {
        FixtureTableMap t = new("t");
        SelectQuery query = new SelectQuery().Select(t.Name).From(t).GroupBy(t.Name).Having(SqlExpression.Sum(t.NameLength).As<long>().GreaterThan(5L)).Where(t.Id.As<long>().EqualTo(7L));
        Assert.Equal("SELECT `t`.`name` FROM `template` AS `t` WHERE `t`.`id` = @p0 GROUP BY `t`.`name` HAVING SUM(`t`.`name_length`) > @p1", Sql.GetMySql(query));
    }

    /// <summary>
    /// Checks that a value of another type in Set, Value, Rows or on a typed expression is a compile error; the columns by name accept any value.
    /// </summary>
    [Fact]
    public void RefusesValuesOfAnotherTypeAtCompileTime()
    {
        Assert.Empty(GetCompileErrors("FixtureTableMap t = new(); var update = new UpdateQuery().Update(t).Set(t.Id, 1).Set(\"anything\", \"x\"); var insert = new InsertQuery().Into(t).Value(t.Notes, null).Values((\"name\", 1));"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(); var update = new UpdateQuery().Update(t).Set(t.Id, \"x\");"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(); var update = new UpdateQuery().Update(t).Set(t.Id, t.Name);"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(); var insert = new InsertQuery().Into(t).Value(t.Status, \"draft\");"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(); var insert = new InsertQuery().Into(t).Values((t.Name, \"a\"));"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(); var insert = new InsertQuery().Into(t).Rows(new[] { 1 }, (row, item) => row.Value(t.Name, item));"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(); var where = SqlExpression.Sum(t.NameLength).As<long>().GreaterThan(\"x\");"));
    }

    /// <summary>
    /// Checks that the arithmetic of numeric columns is typed: it accepts values, columns and expressions of the type of the column, also for the columns that accept NULL,
    /// gives an expression that Set accepts for a column of the same type, and refuses values of another type and non-numeric columns at compile time.
    /// </summary>
    [Fact]
    public void TypesTheArithmeticOfNumericColumns()
    {
        FixtureTableMap t = new("t");
        ColumnMap<int?> age = new(t, "age");
        ColumnMap<int?> other = new(t, "other");
        Assert.Equal("SELECT `t`.`id` + @p0, `t`.`id` - `t`.`name_length`, `t`.`id` * SUM(`x`), `t`.`id` / @p1 FROM `template` AS `t`",
            Sql.GetMySql(new SelectQuery().Select(SqlExpression.Add(t.Id, 1), SqlExpression.Subtract(t.Id, t.NameLength), SqlExpression.Multiply(t.Id, SqlExpression.Sum("x")), SqlExpression.Divide(t.Id, 2)).From(t)));
        Assert.Equal("SELECT `t`.`age` + @p0, `t`.`age` - `t`.`other`, `t`.`age` * @p1, `t`.`age` / `t`.`other` FROM `template` AS `t`",
            Sql.GetMySql(new SelectQuery().Select(SqlExpression.Add(age, 1), SqlExpression.Subtract(age, other), SqlExpression.Multiply(age, 2), SqlExpression.Divide(age, other)).From(t)));
        Assert.Equal("UPDATE `template` AS `t` SET `name_length` = `t`.`name_length` + @p0 WHERE `t`.`id` = @p1",
            Sql.GetMySql(new UpdateQuery().Update(t).Set(t.NameLength, SqlExpression.Add(t.NameLength, 1)).Where(t.Id.EqualTo(9))));

        Assert.Empty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var update = new UpdateQuery().Update(t).Set(t.NameLength, SqlExpression.Add(t.NameLength, 1)); var plain = SqlExpression.Add(SqlExpression.Sum(\"x\"), 1);"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var sum = SqlExpression.Add(t.Id, \"x\");"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var sum = SqlExpression.Add(t.Id, System.DateTime.Now);"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var sum = SqlExpression.Add(t.Id, 1L);"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var sum = SqlExpression.Add(t.Name, 1);"));
        Assert.NotEmpty(GetCompileErrors("FixtureTableMap t = new(\"t\"); var update = new UpdateQuery().Update(t).Set(t.Name, SqlExpression.Add(t.Id, 1));"));
    }

    /// <summary>
    /// Compiles a statement against Zenze and the templates, and returns its errors
    /// </summary>
    /// <param name="statement">The statement, in a method body</param>
    /// <returns>The compile errors</returns>
    private static Diagnostic[] GetCompileErrors(string statement)
    {
        string code = $"using Zenze.Queries.Clauses; using Zenze.Queries.Modifiers; using Zenze.Queries.Sessions; using Zenze.Queries.Statements; using Zenze.Queries.Expressions; using Zenze.Queries.Predicates; using Zenze.TestFixtures;\npublic static class Probe {{ public static void Run() {{ {statement} }} }}";
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("Probe", [CSharpSyntaxTree.ParseText(code)],
            trustedAssemblies.Append(typeof(FixtureTableMap).Assembly.Location).Append(typeof(SelectQuery).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        return [.. compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];
    }
}
