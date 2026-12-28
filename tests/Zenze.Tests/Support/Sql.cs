using System.Collections.Generic;
using Zenze.Providers.MySql;
using Zenze.Queries.Statements;

namespace Zenze.Tests.Support;

/// <summary>
/// Builds queries with the dialects under test
/// </summary>
public static class Sql
{
    /// <summary>
    /// Gets the SQL text of a query in the MySQL dialect.
    /// </summary>
    public static string GetMySql(IQuery query) => query.GetQuery(MySqlDialect.Instance).query;

    /// <summary>
    /// Gets the SQL text of a query in the standard SQL dialect.
    /// </summary>
    public static string GetAnsiSql(IQuery query) => query.GetQuery(AnsiSqlDialect.Instance).query;

    /// <summary>
    /// Gets the parameters of a query built in the MySQL dialect.
    /// </summary>
    public static Dictionary<string, object?> GetMySqlParameters(IQuery query) => query.GetQuery(MySqlDialect.Instance).parameters;
}
