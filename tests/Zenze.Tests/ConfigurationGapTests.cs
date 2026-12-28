using System;
using System.Threading.Tasks;
using MySqlConnector;
using Xunit;
using Zenze.Cli;
using Zenze.Providers.MySql;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;
using Zenze.TestFixtures;
using static Zenze.Tests.Support.Sql;

namespace Zenze.Tests;

/// <summary>
/// Protects the less common paths of the configuration of Zenze: the options of the command line, the data sources shared by the application,
/// the values of a generated enumeration and the writes of raw and typed values.
/// </summary>
public sealed class ConfigurationGapTests
{
    /// <summary>
    /// Checks that the scaffolder accepts the manual GUID policy, the automatic suffix policy and the ORM mode, and the migrator accepts the postgres alias and refuses an unknown option.
    /// </summary>
    [Fact]
    public void CommandLineAcceptsEveryNamedValue()
    {
        ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "sqlite", "--output", "Data", "--namespace", "Shop.Data", "--guid-policy", "manual", "--entity-suffix-policy", "auto", "--mode", "orm"], "Data Source=a.db");
        Assert.Equal((GuidPolicy.Manual, EntitySuffixPolicy.Auto, ScaffoldMode.Orm), (arguments.GuidPolicy, arguments.EntitySuffixPolicy, arguments.Mode));
        Assert.Equal("postgresql", MigrateArguments.Parse(["migrate", "--provider", "postgres", "--directory", "M"], "Host=db").Provider);
        Assert.Equal("postgresql", MigrateArguments.Parse(["migrate", "--provider", "postgresql", "--directory", "M"], "Host=db").Provider);
        Assert.Throws<ArgumentException>(() => MigrateArguments.Parse(["migrate", "--provider", "sqlite", "--directory", "M", "--unknown", "x"], "Data Source=a.db"));
    }

    /// <summary>
    /// Checks that the data sources are disposed with the application, also the ones created, and a data source that fails to be created is created again at the next request.
    /// </summary>
    [Fact]
    public async Task DataSourcesAreDisposedAndFailedOnesAreCreatedAgain()
    {
        ZenzeDataSources dataSources = new();
        Assert.Throws<InvalidOperationException>(() => dataSources.GetSessionFactory(MySqlDialect.Instance, "Server=a", _ => throw new InvalidOperationException("no data source")));
        QuerySessionFactory factory = dataSources.GetSessionFactory(MySqlDialect.Instance, "Server=a", connectionString => new MySqlDataSource(connectionString));
        Assert.NotNull(factory.DataSource);
        Assert.NotNull(factory.DataSource.CreateConnection());
        dataSources.Dispose();

        //dopo la dispose la data source non crea più connessioni
        Assert.Throws<ObjectDisposedException>(() => factory.DataSource.CreateConnection());

        ZenzeDataSources asyncDataSources = new();
        QuerySessionFactory asyncFactory = asyncDataSources.GetSessionFactory(MySqlDialect.Instance, "Server=b", connectionString => new MySqlDataSource(connectionString));
        await asyncDataSources.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => asyncFactory.DataSource.CreateConnection());
    }

    /// <summary>
    /// Checks that a generated enumeration refuses a text or a value that is not one of its columns, and an INSERT row accepts an expression for a typed column.
    /// </summary>
    [Fact]
    public void EnumerationsRefuseUnknownValuesAndInsertRowsAcceptExpressions()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FixtureEnums.GetStatus("archived"));
        Assert.Throws<ArgumentOutOfRangeException>(() => FixtureEnums.GetDbValue((FixtureEnums.Status)99));
        FixtureTableMap plain = new();
        Assert.Equal("INSERT INTO `template` (`name`, `created_at`) VALUES (@p0, CURRENT_TIMESTAMP)",
            GetMySql(new InsertQuery().Into(plain).Rows(["a"], (row, item) => row.Value(plain.Name, item).Value(plain.CreatedAt, SqlExpression.CurrentTimestamp()))));
    }

    /// <summary>
    /// Checks that a raw operand is written as given, GROUP_CONCAT accepts an expression, and a window can order by more expressions.
    /// </summary>
    [Fact]
    public void RawOperandsGroupConcatOfExpressionsAndWindowsWithMoreOrders()
    {
        Assert.Equal("`a` = x + 1", GetMySql(new SelectQuery().From("t").Where(new PredicateCollection().AddRelation("a", SqlExpression.Raw("x + 1"))))["SELECT * FROM `t` WHERE ".Length..]);
        Assert.Equal("GROUP_CONCAT(LOWER(`n`))", GetMySql(new SelectQuery().Select(SqlExpression.GroupConcat(SqlExpression.Lower("n"))).From("t"))["SELECT ".Length..^" FROM `t`".Length]);
        Assert.Equal("SUM(`t`) OVER (ORDER BY `a` ASC, `b` DESC)", GetMySql(new SelectQuery().Select(SqlExpression.Sum("t").Over(SqlWindow.OrderBy("a").OrderBy("b", SortDirection.Descending))).From("t"))["SELECT ".Length..^" FROM `t`".Length]);
    }
}
