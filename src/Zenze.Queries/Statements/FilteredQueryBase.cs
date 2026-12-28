using System;
using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;
using Zenze.Queries.Tables;

namespace Zenze.Queries.Statements;

/// <summary>
/// Provides the base class of the queries that read or change rows of tables: the tables (FROM, or the target of UPDATE and DELETE), the joins and the WHERE clause
/// </summary>
/// <typeparam name="TQuery">The concrete query type, returned for fluent method chaining</typeparam>
public abstract class FilteredQueryBase<TQuery> : QueryBase<TQuery>
    where TQuery : FilteredQueryBase<TQuery>
{
    /// <summary>
    /// Holds the conditions of the WHERE clause
    /// </summary>
    private PredicateCollection _wherePredicateCollection = new PredicateCollection();

    /// <summary>
    /// Gets the tables of the query, in order: the FROM tables, or the tables changed by UPDATE and DELETE
    /// </summary>
    internal List<Table> Tables { get; private protected set; } = [];

    /// <summary>
    /// Gets the JOIN clauses, in order
    /// </summary>
    internal List<Join> Joins { get; private protected set; } = [];

    /// <summary>
    /// Gets the collection of predicates for the WHERE clause
    /// </summary>
    public PredicateCollection GetWhere() => _wherePredicateCollection;

    /// <summary>
    /// Sets the condition of the WHERE clause: a second call replaces the first, and an empty condition removes it. To join conditions, build the one you want
    /// (e.g. <c>new PredicateCollection().Add(a).AddAnd(b)</c>) and pass it once. The query keeps the collection passed, not a copy: <see cref="GetWhere"/> returns that object,
    /// so adding to it changes the condition passed, and the conditions added later are written too
    /// </summary>
    /// <param name="predicateCollection">The condition</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentNullException">Thrown when the condition is null</exception>
    public TQuery Where(PredicateCollection predicateCollection)
    {
        ArgumentNullException.ThrowIfNull(predicateCollection);
        _wherePredicateCollection = predicateCollection;
        return Self;
    }

    /// <summary>
    /// Sets the condition of the WHERE clause without leaving the chain: the function receives the current condition, to add to it with its methods
    /// (e.g. <c>Where(w => w.AddComparison("o.status", "paid").AddIsNull("o.deleted_at"))</c>), and returns the condition to use
    /// </summary>
    /// <param name="addConditions">Receives the current condition, the one returned by <see cref="GetWhere"/>, and returns the condition to use</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentNullException">Thrown when the function is null</exception>
    public TQuery Where(Func<PredicateCollection, PredicateCollection> addConditions)
    {
        ArgumentNullException.ThrowIfNull(addConditions);
        _wherePredicateCollection = addConditions(_wherePredicateCollection);
        return Self;
    }

    /// <summary>
    /// Adds a table to the tables of the query
    /// </summary>
    /// <param name="table">The table to add</param>
    private protected void AddSourceTable(Table table) => Tables.Add(table);

    /// <summary>
    /// Writes the tables and the joins of the query
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <exception cref="InvalidOperationException">Thrown when the query has no table</exception>
    private protected void AppendTablesAndJoins(QueryBuildContext ctx)
    {
        if (Tables.Count == 0) throw new InvalidOperationException("The query must have at least one table before its JOIN clauses");
        if (Joins.Count == 0)
        {
            AppendList(ctx, Tables);
            return;
        }

        //se ci sono JOIN unisco le tabelle con CROSS JOIN invece della virgola, che ha precedenza più bassa e nasconderebbe le tabelle alle condizioni ON
        for (int i = 0; i < Tables.Count; i++)
        {
            if (i > 0) ctx.Sql.Append(' ').Append(ctx.Dialect.GetJoinKeyword(JoinType.Cross)).Append(' ');
            Tables[i].AppendTo(ctx);
        }
        foreach (Join join in Joins)
        {
            join.AppendTo(ctx);
        }
    }

    /// <summary>
    /// Writes the WHERE clause, if it has conditions
    /// </summary>
    /// <param name="ctx">The build context</param>
    private protected void AppendWhere(QueryBuildContext ctx)
    {
        if (_wherePredicateCollection.LinkedPredicates.Count == 0) return;
        ctx.Sql.Append(" WHERE ");
        _wherePredicateCollection.AppendTo(ctx);
    }

    /// <summary>
    /// Replaces the tables, joins and WHERE conditions with copies, so that a cloned query does not share them with the original
    /// </summary>
    private protected void CopyFilterState()
    {
        Tables = [.. Tables];
        Joins = [.. Joins];
        _wherePredicateCollection = CopyPredicates(_wherePredicateCollection);
    }

    /// <summary>
    /// Copies a predicate collection, so that later changes to the original do not change the copy
    /// </summary>
    /// <param name="predicates">The predicates to copy</param>
    /// <returns>The copy</returns>
    private protected static PredicateCollection CopyPredicates(PredicateCollection predicates)
    {
        PredicateCollection copy = new();
        foreach (LinkedPredicate linked in predicates.LinkedPredicates)
        {
            copy.Add(linked.Predicate, linked.LogicalOperator);
        }
        return copy;
    }

    /// <summary>
    /// Adds a JOIN of the given type on the given condition
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, TableMapBase table2, PredicateCollection joinPredicate)
    {
        if (joinType == JoinType.Cross) throw new ArgumentException("A CROSS JOIN has no condition: use CrossJoin", nameof(joinType));
        Joins.Add(new Join { JoinType = joinType, Table = CreateMappedTable(table2), Condition = joinPredicate });
        return Self;
    }

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, TableMapBase table2, string column1, string column2) => Join(joinType, table2, new PredicateCollection().AddRelation(new MappedTableColumnExpression(table2, column1), column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, TableMapBase table2, ISqlExpression column1, string column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, TableMapBase table2, string column1, ISqlExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(new MappedTableColumnExpression(table2, column1), column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, TableMapBase table2, IUntypedExpression column1, ISqlExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, TableMapBase table2, ISqlExpression column1, IUntypedExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, TableMapBase table2, IUntypedExpression column1, IUntypedExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, TableMapBase table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on the given condition
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (string TableName, string? TableAlias) table2, PredicateCollection joinPredicate)
    {
        if (joinType == JoinType.Cross) throw new ArgumentException("A CROSS JOIN has no condition: use CrossJoin", nameof(joinType));
        Joins.Add(new Join { JoinType = joinType, Table = CreateNamedTable(table2), Condition = joinPredicate });
        return Self;
    }

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (string TableName, string? TableAlias) table2, string column1, string column2) => Join(joinType, table2, new PredicateCollection().AddRelation(Qualify(GetTableReference(table2), column1), column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (string TableName, string? TableAlias) table2, ISqlExpression column1, string column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (string TableName, string? TableAlias) table2, string column1, ISqlExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(Qualify(GetTableReference(table2), column1), column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (string TableName, string? TableAlias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (string TableName, string? TableAlias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (string TableName, string? TableAlias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, (string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, (string TableName, string? TableAlias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, (string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a INNER JOIN on the given condition
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin(TableMapBase table2, PredicateCollection joinPredicate) => Join(JoinType.Inner, table2, joinPredicate);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin(TableMapBase table2, string column1, string column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin(TableMapBase table2, ISqlExpression column1, string column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin(TableMapBase table2, string column1, ISqlExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin(TableMapBase table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin(TableMapBase table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin(TableMapBase table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>(TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>(TableMapBase table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>(TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on the given condition
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((string TableName, string? TableAlias) table2, PredicateCollection joinPredicate) => Join(JoinType.Inner, table2, joinPredicate);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((string TableName, string? TableAlias) table2, string column1, string column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((string TableName, string? TableAlias) table2, ISqlExpression column1, string column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((string TableName, string? TableAlias) table2, string column1, ISqlExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((string TableName, string? TableAlias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((string TableName, string? TableAlias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((string TableName, string? TableAlias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on the given condition
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin(TableMapBase table2, PredicateCollection joinPredicate) => Join(JoinType.Left, table2, joinPredicate);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin(TableMapBase table2, string column1, string column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin(TableMapBase table2, ISqlExpression column1, string column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin(TableMapBase table2, string column1, ISqlExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin(TableMapBase table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin(TableMapBase table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin(TableMapBase table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>(TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>(TableMapBase table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>(TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on the given condition
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((string TableName, string? TableAlias) table2, PredicateCollection joinPredicate) => Join(JoinType.Left, table2, joinPredicate);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((string TableName, string? TableAlias) table2, string column1, string column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((string TableName, string? TableAlias) table2, ISqlExpression column1, string column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((string TableName, string? TableAlias) table2, string column1, ISqlExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((string TableName, string? TableAlias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((string TableName, string? TableAlias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((string TableName, string? TableAlias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on the given condition
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin(TableMapBase table2, PredicateCollection joinPredicate) => Join(JoinType.Right, table2, joinPredicate);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin(TableMapBase table2, string column1, string column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin(TableMapBase table2, ISqlExpression column1, string column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin(TableMapBase table2, string column1, ISqlExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin(TableMapBase table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin(TableMapBase table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin(TableMapBase table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>(TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>(TableMapBase table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>(TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on the given condition
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((string TableName, string? TableAlias) table2, PredicateCollection joinPredicate) => Join(JoinType.Right, table2, joinPredicate);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((string TableName, string? TableAlias) table2, string column1, string column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((string TableName, string? TableAlias) table2, ISqlExpression column1, string column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((string TableName, string? TableAlias) table2, string column1, ISqlExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((string TableName, string? TableAlias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((string TableName, string? TableAlias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((string TableName, string? TableAlias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on the given condition
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin(TableMapBase table2, PredicateCollection joinPredicate) => Join(JoinType.Full, table2, joinPredicate);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin(TableMapBase table2, string column1, string column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin(TableMapBase table2, ISqlExpression column1, string column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin(TableMapBase table2, string column1, ISqlExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin(TableMapBase table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin(TableMapBase table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin(TableMapBase table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>(TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>(TableMapBase table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>(TableMapBase table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on the given condition
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((string TableName, string? TableAlias) table2, PredicateCollection joinPredicate) => Join(JoinType.Full, table2, joinPredicate);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((string TableName, string? TableAlias) table2, string column1, string column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((string TableName, string? TableAlias) table2, ISqlExpression column1, string column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">The column of the joined table; qualified with the joined table's alias or name unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((string TableName, string? TableAlias) table2, string column1, ISqlExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((string TableName, string? TableAlias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((string TableName, string? TableAlias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((string TableName, string? TableAlias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The table to join, with its optional alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>((string TableName, string? TableAlias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on the given condition
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (IQuery Query, string Alias) table2, PredicateCollection joinPredicate)
    {
        if (joinType == JoinType.Cross) throw new ArgumentException("A CROSS JOIN has no condition: use CrossJoin", nameof(joinType));
        Joins.Add(new Join { JoinType = joinType, Table = CreateNestedTable(table2), Condition = joinPredicate });
        return Self;
    }

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (IQuery Query, string Alias) table2, string column1, string column2) => Join(joinType, table2, new PredicateCollection().AddRelation(Qualify(table2.Alias, column1), column2));

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (IQuery Query, string Alias) table2, ISqlExpression column1, string column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (IQuery Query, string Alias) table2, string column1, ISqlExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(Qualify(table2.Alias, column1), column2));

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (IQuery Query, string Alias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (IQuery Query, string Alias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join(JoinType joinType, (IQuery Query, string Alias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, (IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, (IQuery Query, string Alias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a JOIN of the given type with a subquery on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="joinType">The type of join</param>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery Join<T>(JoinType joinType, (IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(joinType, table2, new PredicateCollection().AddRelation(column1, column2));

    /// <summary>
    /// Adds a INNER JOIN with a subquery on the given condition
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((IQuery Query, string Alias) table2, PredicateCollection joinPredicate) => Join(JoinType.Inner, table2, joinPredicate);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((IQuery Query, string Alias) table2, string column1, string column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((IQuery Query, string Alias) table2, ISqlExpression column1, string column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((IQuery Query, string Alias) table2, string column1, ISqlExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((IQuery Query, string Alias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((IQuery Query, string Alias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin((IQuery Query, string Alias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a INNER JOIN with a subquery on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery InnerJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Inner, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on the given condition
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((IQuery Query, string Alias) table2, PredicateCollection joinPredicate) => Join(JoinType.Left, table2, joinPredicate);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((IQuery Query, string Alias) table2, string column1, string column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((IQuery Query, string Alias) table2, ISqlExpression column1, string column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((IQuery Query, string Alias) table2, string column1, ISqlExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((IQuery Query, string Alias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((IQuery Query, string Alias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin((IQuery Query, string Alias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a LEFT JOIN with a subquery on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery LeftJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Left, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on the given condition
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((IQuery Query, string Alias) table2, PredicateCollection joinPredicate) => Join(JoinType.Right, table2, joinPredicate);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((IQuery Query, string Alias) table2, string column1, string column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((IQuery Query, string Alias) table2, ISqlExpression column1, string column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((IQuery Query, string Alias) table2, string column1, ISqlExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((IQuery Query, string Alias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((IQuery Query, string Alias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin((IQuery Query, string Alias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a RIGHT JOIN with a subquery on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery RightJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Right, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on the given condition
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="joinPredicate">The join condition (ON clause)</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((IQuery Query, string Alias) table2, PredicateCollection joinPredicate) => Join(JoinType.Full, table2, joinPredicate);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((IQuery Query, string Alias) table2, string column1, string column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">The column the joined table is matched to, written as given (e.g. "u.id")</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((IQuery Query, string Alias) table2, ISqlExpression column1, string column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">The column of the subquery; qualified with its alias unless it already contains a "."</param>
    /// <param name="column2">The mapped column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((IQuery Query, string Alias) table2, string column1, ISqlExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>, when the first is without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A mapped column or an expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((IQuery Query, string Alias) table2, IUntypedExpression column1, ISqlExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>, when the second is without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A mapped column or an expression of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((IQuery Query, string Alias) table2, ISqlExpression column1, IUntypedExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>, both without a .NET type
    /// </summary>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A column or an expression without a .NET type, of the joined table</param>
    /// <param name="column2">A column or an expression without a .NET type, the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin((IQuery Query, string Alias) table2, IUntypedExpression column1, IUntypedExpression column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>, of the same .NET type
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T> column2) => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>, the first nullable and the second of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A nullable typed column or expression of the joined table</param>
    /// <param name="column2">The typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T?> column1, ITypedExpression<T> column2) where T : struct => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a FULL JOIN with a subquery on <c>column1 = column2</c>, the second nullable and the first of its type without nullability
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the two columns</typeparam>
    /// <param name="table2">The subquery to join as a derived table, with its mandatory alias</param>
    /// <param name="column1">A typed column or expression of the joined table</param>
    /// <param name="column2">The nullable typed column or expression the joined table is matched to</param>
    /// <returns>The updated query</returns>
    public TQuery FullJoin<T>((IQuery Query, string Alias) table2, ITypedExpression<T> column1, ITypedExpression<T?> column2) where T : struct => Join(JoinType.Full, table2, column1, column2);

    /// <summary>
    /// Adds a hint to a mapped table of the query, written right after the table (e.g. <c>AddTableHint(users, IndexHint.Force("idx_email"))</c> with Zenze.Providers.MySql)
    /// </summary>
    /// <param name="table">The mapped table, in the FROM clause or in a JOIN of the query</param>
    /// <param name="hint">The hint, which the database of the query must support</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentNullException">Thrown when the table or the hint is null</exception>
    /// <exception cref="InvalidOperationException">Thrown when the table is not in the query</exception>
    public TQuery AddTableHint(TableMapBase table, ITableHint hint)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(hint);
        Table target = Tables.Concat(Joins.Select(join => join.Table)).FirstOrDefault(candidate => ReferenceEquals(candidate?.TableMap, table)) ?? throw new InvalidOperationException("The table is not in the query: add it with From or a JOIN before its hint");
        target.Hint = hint;
        return Self;
    }

    /// <summary>
    /// Adds a hint to a table of the query given by its alias, or by its name when it has no alias, written right after the table
    /// </summary>
    /// <param name="tableAlias">The alias of the table, or its name when it has none, in the FROM clause or in a JOIN of the query</param>
    /// <param name="hint">The hint, which the database of the query must support</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when the alias is empty</exception>
    /// <exception cref="ArgumentNullException">Thrown when the hint is null</exception>
    /// <exception cref="InvalidOperationException">Thrown when no table or more than one has that alias</exception>
    public TQuery AddTableHint(string tableAlias, ITableHint hint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableAlias);
        ArgumentNullException.ThrowIfNull(hint);
        Table[] matches = [.. Tables.Concat(Joins.Select(join => join.Table)).Where(candidate => candidate != null && (candidate.TableMap?.GetAlias() ?? candidate.Alias ?? candidate.TableName ?? candidate.TableMap?.GetName()) == tableAlias)];
        Table target = matches.Length == 1 ? matches[0] : throw new InvalidOperationException($"{(matches.Length == 0 ? "No table" : "More than one table")} with alias or name '{tableAlias}' in the query");
        target.Hint = hint;
        return Self;
    }

    /// <summary>
    /// Creates a table for a mapped table; its alias is the one of the map instance
    /// </summary>
    /// <param name="table">The mapped table</param>
    /// <returns>The table</returns>
    private protected static Table CreateMappedTable(TableMapBase table) => new() { TableType = TableType.TableMap, TableMap = table };

    /// <summary>
    /// Creates a derived table from a subquery and its alias, which is mandatory
    /// </summary>
    /// <param name="table">The subquery and its alias</param>
    /// <returns>The table</returns>
    /// <exception cref="ArgumentException">Thrown when the alias is empty</exception>
    private protected static Table CreateNestedTable((IQuery Query, string Alias) table)
    {
        if (String.IsNullOrWhiteSpace(table.Alias)) throw new ArgumentException("A subquery used as a table must have an alias", nameof(table));
        return new() { TableType = TableType.NestedQuery, NestedQuery = table.Query, Alias = table.Alias };
    }

    /// <summary>
    /// Creates a table from a name and an optional alias
    /// </summary>
    /// <param name="table">The table name and its alias, or null for none</param>
    /// <returns>The table</returns>
    private protected static Table CreateNamedTable((string TableName, string? TableAlias) table) => new() { TableType = TableType.Table, TableName = table.TableName, Alias = String.IsNullOrWhiteSpace(table.TableAlias) ? null : table.TableAlias };

    /// <summary>
    /// Gets the name used to reference a table in the query: its alias or its name
    /// </summary>
    /// <param name="table">The table name and its alias</param>
    /// <returns>The alias or the name</returns>
    private static string GetTableReference((string TableName, string? TableAlias) table) => String.IsNullOrWhiteSpace(table.TableAlias) ? table.TableName : table.TableAlias;

    /// <summary>
    /// Adds a CROSS JOIN: every row of the previous tables combined with every row of the joined table, without a condition
    /// (e.g. orders by every day of a calendar)
    /// </summary>
    /// <param name="table2">The mapped table to join; its own alias (if any) is used</param>
    /// <returns>The updated query</returns>
    public TQuery CrossJoin(TableMapBase table2)
    {
        Joins.Add(new Join { JoinType = JoinType.Cross, Table = CreateMappedTable(table2) });
        return Self;
    }

    /// <summary>
    /// Adds a CROSS JOIN: every row of the previous tables combined with every row of the joined table, without a condition
    /// </summary>
    /// <param name="table2">The table to join and its optional alias</param>
    /// <returns>The updated query</returns>
    public TQuery CrossJoin((string TableName, string? TableAlias) table2)
    {
        Joins.Add(new Join { JoinType = JoinType.Cross, Table = CreateNamedTable(table2) });
        return Self;
    }

    /// <summary>
    /// Adds a CROSS JOIN with a subquery: every row of the previous tables combined with every row of the subquery
    /// </summary>
    /// <param name="table2">The subquery to join and its alias, which is mandatory</param>
    /// <returns>The updated query</returns>
    public TQuery CrossJoin((IQuery Query, string Alias) table2)
    {
        Joins.Add(new Join { JoinType = JoinType.Cross, Table = CreateNestedTable(table2) });
        return Self;
    }

    /// <summary>
    /// Qualifies a column with a table reference, unless it is already qualified
    /// </summary>
    /// <param name="tableRef">The table alias or name</param>
    /// <param name="column">The column name</param>
    /// <returns>The qualified column name</returns>
    private static string Qualify(string tableRef, string column) => column.Contains('.') ? column : $"{tableRef}.{column}";
}
