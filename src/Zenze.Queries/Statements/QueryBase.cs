using System;
using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Dialects;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;

namespace Zenze.Queries.Statements;

/// <summary>
/// Provides the base class of every query: explicit parameters, tags and optimizer hints, and the build of the SQL text with a dialect
/// </summary>
/// <typeparam name="TQuery">The concrete query type, returned for fluent method chaining</typeparam>
public abstract class QueryBase<TQuery> : IQuery, IChangeQuery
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

    /// <summary>
    /// Gets the modifiers that the dialect writes right after the statement keyword and its hints
    /// </summary>
    internal List<IQueryModifier> Modifiers { get; private protected set; } = [];

    /// <summary>
    /// Holds whether the session prepares the query, or null for the choice of the session
    /// </summary>
    private protected bool? Prepared { get; set; }

    /// <inheritdoc />
    public (string query, Dictionary<string, object?> parameters) GetQuery(SqlDialectBase dialect, QueryFormat format = QueryFormat.Compact)
    {
        QueryBuildContext ctx = new(dialect);
        AppendQuery(ctx);
        string sql = ctx.ToSql();
        return (format == QueryFormat.Indented ? QueryIndenter.Indent(sql, dialect.HasBackslashEscapes, dialect.HasBracketIdentifiers) : sql, ctx.Parameters);
    }

    /// <summary>
    /// Gets the mapped table the query changes, or null for a query that only reads or a table given by name
    /// </summary>
    internal virtual TableMapBase? ChangedTable => null;

    /// <inheritdoc />
    TableMapBase? IChangeQuery.ChangedTable => ChangedTable;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        bool isOuterNested = ctx.IsNested;
        ctx.IsNested = true;
        AppendQuery(ctx);
        ctx.IsNested = isOuterNested;
    }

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
    /// Adds a modifier of the statement, such as <see cref="IgnoreModifier"/>, which the dialect writes when the query is built or refuses if the database has no such variant.
    /// Can be called more than once; a modifier already present is not added again.
    /// </summary>
    /// <param name="modifier">The modifier</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentNullException">Thrown when the modifier is null</exception>
    public TQuery AddModifier(IQueryModifier modifier)
    {
        ArgumentNullException.ThrowIfNull(modifier);
        if (!Modifiers.Contains(modifier)) Modifiers.Add(modifier);
        return Self;
    }

    /// <inheritdoc />
    public bool? GetPrepared() => Prepared;

    /// <summary>
    /// Sets whether the session prepares the query on the server before running it, over the choice of the session
    /// </summary>
    /// <remarks>It changes how the query runs, not its SQL text: preparing pays back for a query run many times on the same connection, and costs one more round trip otherwise. In a batch the choice does not count, because the batch is one command and chooses with its own prepare argument</remarks>
    /// <param name="prepared">True to prepare the query, false to run it without preparing it, null to leave the choice to the session again</param>
    /// <returns>The updated query</returns>
    public TQuery SetPrepared(bool? prepared)
    {
        Prepared = prepared;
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
    /// Writes the modifiers that the dialect has for the statement, right after the keyword and the hints
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="kind">The statement of the query</param>
    /// <returns>True when an <see cref="IgnoreModifier"/> of an INSERT was not written, because the database has no such form: the INSERT then skips the rows that conflict on a unique key with ON CONFLICT DO NOTHING</returns>
    /// <exception cref="NotSupportedException">Thrown when the database has no such modifier for the statement</exception>
    private protected bool AppendModifiers(QueryBuildContext ctx, QueryKind kind)
    {
        //scrivo i modificatori che il dialetto ha; un Ignore di Insert che non ha diventa ON CONFLICT DO NOTHING, ogni altro modificatore non scritto è un errore
        bool skipsConflicts = false;
        foreach (IQueryModifier modifier in Modifiers)
        {
            if (ctx.Dialect.AppendModifier(ctx, kind, modifier)) continue;
            if (kind == QueryKind.Insert && modifier is IgnoreModifier)
            {
                skipsConflicts = true;
                continue;
            }
            throw new NotSupportedException($"{ctx.Dialect.GetType().Name} does not support the {modifier.GetType().Name} modifier on a {kind.ToString().ToUpperInvariant()}");
        }
        return skipsConflicts;
    }

    /// <summary>
    /// Replaces the tags, hints, modifiers and explicit parameters with copies, so that a cloned query does not share them with the original
    /// </summary>
    private protected void CopyBaseState()
    {
        Tags = [.. Tags];
        Hints = [.. Hints];
        Modifiers = [.. Modifiers];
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
