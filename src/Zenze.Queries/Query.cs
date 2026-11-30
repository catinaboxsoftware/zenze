using Zenze.Queries.Expressions;
using Zenze.Queries.Indexes;
using Zenze.Queries.Mapping;

namespace Zenze.Queries;

/// <summary>
/// Starts the queries with the SQL statement they write, so that the code reads like the SQL from the first word:
/// <c>Query.Select(...).From(o)</c>, <c>Query.InsertInto(u).Values(...)</c>, <c>Query.Update(o).Set(...)</c>, <c>Query.DeleteFrom(s).Where(...)</c>.
/// Each method returns a new query, the same as created with <c>new</c>.
/// </summary>
public static class Query
{
    /// <summary>
    /// Starts a SELECT with columns by name
    /// </summary>
    /// <param name="columnNames">The column names (e.g. "o.id")</param>
    /// <returns>The new query</returns>
    public static SelectQuery Select(params string[] columnNames) => new SelectQuery().Select(columnNames);

    /// <summary>
    /// Starts a SELECT with columns by name, each with an optional alias (e.g. <c>Query.Select(("o.id", null), ("o.total", "amount"))</c>)
    /// </summary>
    /// <param name="columns">The column names, each with its alias or null</param>
    /// <returns>The new query</returns>
    public static SelectQuery Select(params (string ColumnName, string? Alias)[] columns) => new SelectQuery().Select(columns);

    /// <summary>
    /// Starts a SELECT with mapped columns and expressions, each with the alias given by <c>As</c>, if any
    /// </summary>
    /// <param name="expressions">The mapped columns and expressions (e.g. <c>o.Id, o.Total.As("amount")</c>)</param>
    /// <returns>The new query</returns>
    public static SelectQuery Select(params ISqlExpression[] expressions) => new SelectQuery().Select(expressions);

    /// <summary>
    /// Starts an INSERT into a table
    /// </summary>
    /// <param name="tableName">The table name, optionally qualified with the schema</param>
    /// <returns>The new query</returns>
    public static InsertQuery InsertInto(string tableName) => new InsertQuery().Into(tableName);

    /// <summary>
    /// Starts an INSERT into a mapped table, with its schema
    /// </summary>
    /// <param name="table">The mapped table</param>
    /// <returns>The new query</returns>
    public static InsertQuery InsertInto(ITableMap table) => new InsertQuery().Into(table);

    /// <summary>
    /// Starts an UPDATE of a table
    /// </summary>
    /// <param name="tableName">The table name, optionally qualified with the schema</param>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="indexHint">The index hint of the table, or null for none</param>
    /// <returns>The new query</returns>
    public static UpdateQuery Update(string tableName, string? alias = null, IndexHint? indexHint = null) => new UpdateQuery().Update(tableName, alias, indexHint);

    /// <summary>
    /// Starts an UPDATE of a mapped table, with its alias and schema
    /// </summary>
    /// <param name="table">The mapped table</param>
    /// <param name="indexHint">The index hint of the table, or null for none</param>
    /// <returns>The new query</returns>
    public static UpdateQuery Update(ITableMap table, IndexHint? indexHint = null) => new UpdateQuery().Update(table, indexHint);

    /// <summary>
    /// Starts a DELETE from a table
    /// </summary>
    /// <param name="tableName">The table name, optionally qualified with the schema</param>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="indexHint">The index hint of the table, or null for none; allowed only in a DELETE with joins</param>
    /// <returns>The new query</returns>
    public static DeleteQuery DeleteFrom(string tableName, string? alias = null, IndexHint? indexHint = null) => new DeleteQuery().From(tableName, alias, indexHint);

    /// <summary>
    /// Starts a DELETE from a mapped table, with its alias and schema
    /// </summary>
    /// <param name="table">The mapped table</param>
    /// <param name="indexHint">The index hint of the table, or null for none; allowed only in a DELETE with joins</param>
    /// <returns>The new query</returns>
    public static DeleteQuery DeleteFrom(ITableMap table, IndexHint? indexHint = null) => new DeleteQuery().From(table, indexHint);
}
