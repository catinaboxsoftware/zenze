using System;
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Providers.Sqlite;
using Zenze.Providers.SqlServer;
using Zenze.Queries;
using Zenze.Queries.Dialects;
using Zenze.Queries.Predicates;
using Zenze.TestFixtures;

namespace Zenze.Benchmarks;

/// <summary>
/// Measures what the query builder alone costs, without a database: creating a query and writing its SQL and its parameters in each dialect
/// </summary>
[MemoryDiagnoser]
public class QueryBuildBenchmarks
{
    /// <summary>
    /// The map of the table
    /// </summary>
    private readonly FixtureTableMap _table = new("t");

    /// <summary>
    /// Gets or sets the name of the dialect
    /// </summary>
    [Params("MySql", "PostgreSql", "Sqlite", "SqlServer")]
    public string Dialect { get; set; } = "";

    /// <summary>
    /// Gets the dialect with the name of the run
    /// </summary>
    private SqlDialectBase CurrentDialect => Dialect switch
    {
        "MySql" => MySqlDialect.Instance,
        "PostgreSql" => PostgreSqlDialect.Instance,
        "Sqlite" => SqliteDialect.Instance,
        _ => SqlServerDialect.Instance
    };

    /// <summary>
    /// Builds a select with a join, conditions, an order and a limit
    /// </summary>
    [Benchmark]
    public (string, Dictionary<string, object?>) Select() => new SelectQuery()
        .Select(_table.Id, _table.Name, _table.CreatedAt)
        .From(_table)
        .InnerJoin(("users", "u"), "id", "t.user_id")
        .Where(_table.Status.EqualTo(FixtureEnums.Status.Draft).AddAnd(_table.Id.GreaterThan(100)))
        .OrderBy(_table.Id)
        .Limit(20)
        .GetQuery(CurrentDialect);

    /// <summary>
    /// Builds an insert that reads back the key
    /// </summary>
    [Benchmark]
    public (string, Dictionary<string, object?>) Insert()
    {
        InsertQuery query = new InsertQuery()
            .Into(_table)
            .Value(_table.Name, "name")
            .Value(_table.Notes, "some notes")
            .Value(_table.CreatedAt, new DateTime(2026, 1, 1));
        return (Dialect == "MySql" ? query : query.Returning(_table.Id)).GetQuery(CurrentDialect);
    }

    /// <summary>
    /// Builds an update of one column by key
    /// </summary>
    [Benchmark]
    public (string, Dictionary<string, object?>) Update() => new UpdateQuery()
        .Update(_table)
        .Set(_table.Notes, "other notes")
        .Where(_table.Id.EqualTo(7000))
        .GetQuery(CurrentDialect);
}
