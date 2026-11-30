using System;
using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Dialects;

namespace Zenze.Queries;

/// <summary>
/// Base class of every query: explicit parameters, tags and optimizer hints, and the build of the SQL text with a dialect
/// </summary>
/// <typeparam name="TQuery">The concrete query type, returned for fluent method chaining</typeparam>
public abstract class QueryBase<TQuery> : IQuery
    where TQuery : QueryBase<TQuery>
{
    /// <summary>
    /// Gets the concrete query type for fluent method chaining
    /// </summary>
    private protected TQuery Self => (TQuery)this;

    /// <inheritdoc />
    public Dictionary<string, object?> Parameters { get; set; } = [];

    /// <summary>
    /// Gets the comments written before the query
    /// </summary>
    internal List<string> Tags { get; private protected set; } = [];

    /// <summary>
    /// Gets the optimizer hints written right after the statement keyword
    /// </summary>
    internal List<OptimizerHint> Hints { get; private protected set; } = [];

    /// <inheritdoc />
    public (string query, Dictionary<string, object?> parameters) GetQuery(SqlDialectBase dialect, QueryFormat format = QueryFormat.Compact)
    {
        QueryBuildContext ctx = new(dialect);
        AppendQuery(ctx);
        string sql = ctx.ToSql();
        return (format == QueryFormat.Indented ? QueryIndenter.Indent(sql, dialect.HasBackslashEscapes) : sql, ctx.Parameters);
    }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => AppendQuery(ctx);

    /// <summary>
    /// Writes the query into the build context, for <see cref="IQueryStub.AppendQueryStub"/>
    /// </summary>
    /// <param name="ctx">The build context</param>
    private protected abstract void AppendQuery(QueryBuildContext ctx);

    /// <summary>
    /// Adds a comment at the start of the query (e.g. <c>/* UsersCrudder.SelectByPrimaryKeyAsync */</c>), so that a DBA can find
    /// where a query comes from in the slow log or the process list. Can be called more than once; a tag already present is not added again.
    /// </summary>
    /// <param name="tag">The comment text; "*/" and "/*" are neutralized, so that the text can neither close the comment nor open one inside it (PostgreSQL nests them)</param>
    /// <returns>The updated query</returns>
    public TQuery AddTag(string tag)
    {
        if (!String.IsNullOrWhiteSpace(tag) && !Tags.Contains(tag)) Tags.Add(tag);
        return Self;
    }

    /// <summary>
    /// Adds optimizer hints, written by the dialect right after the statement keyword (SELECT, INSERT, UPDATE, DELETE)
    /// (e.g. <c>AddHint(OptimizerHint.MaxExecutionTime(1000), OptimizerHint.JoinOrder("o", "u"))</c> with Zenze.Providers.MySql)
    /// </summary>
    /// <param name="hints">The hints</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentNullException">Thrown when a hint is null</exception>
    public TQuery AddHint(params OptimizerHint[] hints)
    {
        if (hints is null || hints.Any(hint => hint is null)) throw new ArgumentNullException(nameof(hints), "Optimizer hints cannot be null");
        Hints.AddRange(hints);
        return Self;
    }

    /// <summary>
    /// Registers the explicit parameters and writes the tags, at the start of the query
    /// </summary>
    /// <param name="ctx">The build context</param>
    private protected void AppendHeader(QueryBuildContext ctx)
    {
        ctx.AddParameters(Parameters);

        //apro il commento sempre con "/* " (con lo spazio), così non diventa un hint "/*+" o un commento eseguibile "/*!" di MySQL; nel testo neutralizzo "*/" e "/*", perché PostgreSQL annida i commenti
        foreach (string tag in Tags)
        {
            ctx.Sql.Append("/* ").Append(tag.Replace("*/", "* /").Replace("/*", "/ *")).Append(" */ ");
        }
    }

    /// <summary>
    /// Writes the optimizer hints, if any, right after the statement keyword
    /// </summary>
    /// <param name="ctx">The build context</param>
    private protected void AppendHints(QueryBuildContext ctx)
    {
        if (Hints.Count > 0) ctx.Dialect.AppendOptimizerHints(ctx, Hints);
    }

    /// <summary>
    /// Replaces the tags, hints and explicit parameters with copies, so that a cloned query does not share them with the original
    /// </summary>
    private protected void CopyBaseState()
    {
        Tags = [.. Tags];
        Hints = [.. Hints];
        Parameters = new(Parameters);
    }

    /// <summary>
    /// Writes a comma-separated list of query stubs
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="stubs">The stubs to write</param>
    private protected static void AppendList(QueryBuildContext ctx, IEnumerable<IQueryStub> stubs)
    {
        bool first = true;
        foreach (IQueryStub stub in stubs)
        {
            if (!first) ctx.Sql.Append(", ");
            stub.AppendQueryStub(ctx);
            first = false;
        }
    }
}
