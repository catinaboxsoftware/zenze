using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Zenze.Queries.Expressions;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents a collection of predicates that can be used whenever a query supports predicates, such as in a WHERE or HAVING clause, or in a JOIN condition
/// </summary>
public class PredicateCollection : IPredicate
{
    /// <summary>
    /// Holds the predicates of the collection, with the logical operator linking each to the previous one
    /// </summary>
    private readonly List<LinkedPredicate> _linkedPredicates = [];

    /// <summary>
    /// Gets the list of predicates in the collection, linked by their logical operators.
    /// </summary>
    internal IReadOnlyList<LinkedPredicate> LinkedPredicates => _linkedPredicates;

    /// <summary>
    /// Gets the number of conditions in the collection, a nested collection counting as one
    /// </summary>
    public int Count => _linkedPredicates.Count;

    /// <summary>
    /// Adds a predicate to the collection with an optional logical operator to combine it with the previous predicate.
    /// Any <see cref="IPredicate"/> is accepted, so custom (e.g. database specific) predicates can be added through extension methods;
    /// a <see cref="PredicateCollection"/> is written in parentheses when, at build time, it has more conditions.
    /// </summary>
    /// <param name="predicate">The predicate to add</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection Add(IPredicate predicate, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        _linkedPredicates.Add(new LinkedPredicate(predicate, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds a predicate to the collection with an AND logical operator
    /// </summary>
    /// <param name="predicate">The predicate to add</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddAnd(IPredicate predicate) => Add(predicate, LogicalOperator.And);

    /// <summary>
    /// Adds a comparison predicate to the collection with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TValue"></typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparison<TValue>(string columnName, TValue value, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        ThrowIfOperator(value, nameof(value));
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.Comparison,
            LeftOperand = new PredicateOperand { ColumnName = columnName, OperandType = PredicateOperandType.Column },
            Operator = op,
            RightOperand = CreateValueOperand(value)
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds a comparison predicate to the collection with an AND logical operator
    /// </summary>
    /// <typeparam name="TValue"></typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonAnd<TValue>(string columnName, TValue value, Operator op = Operator.Equals) => AddComparison(columnName, value, op, LogicalOperator.And);

    /// <summary>
    /// Adds a comparison predicate to the collection with an OR logical operator
    /// </summary>
    /// <typeparam name="TValue"></typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonOr<TValue>(string columnName, TValue value, Operator op = Operator.Equals) => AddComparison(columnName, value, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a comparison predicate between an SQL expression (e.g. <c>SqlExpression.Count()</c>) and a value, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the value</typeparam>
    /// <param name="expression">The SQL expression</param>
    /// <param name="value">The value, parametrized in the query (a query is written as a subquery, a mapped column or an expression as such)</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparison<TExpression, TValue>(TExpression expression, TValue value, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And) where TExpression : IUntypedExpression => AddExpressionComparison(expression, value, op, logicalOperator);

    /// <summary>
    /// Adds a comparison predicate between an SQL expression (e.g. <c>SqlExpression.Count()</c>) and a value with an AND logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the value</typeparam>
    /// <param name="expression">The SQL expression</param>
    /// <param name="value">The value, parametrized in the query (a query is written as a subquery, a mapped column or an expression as such)</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonAnd<TExpression, TValue>(TExpression expression, TValue value, Operator op = Operator.Equals) where TExpression : IUntypedExpression => AddComparison(expression, value, op, LogicalOperator.And);

    /// <summary>
    /// Adds a comparison predicate between an SQL expression (e.g. <c>SqlExpression.Count()</c>) and a value with an OR logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the value</typeparam>
    /// <param name="expression">The SQL expression</param>
    /// <param name="value">The value, parametrized in the query (a query is written as a subquery, a mapped column or an expression as such)</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonOr<TExpression, TValue>(TExpression expression, TValue value, Operator op = Operator.Equals) where TExpression : IUntypedExpression => AddComparison(expression, value, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a comparison between a typed expression and a value of its type, written as the database stores it (e.g. an enumeration as its text), with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="value">The value, converted by the expression and parametrized</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    [OverloadResolutionPriority(1)]
    public PredicateCollection AddComparison<T>(ITypedExpression<T> expression, T value, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And) => AddExpressionComparison(expression, expression.GetDbValue(value), op, logicalOperator);

    /// <summary>
    /// Adds a comparison between a typed expression and a value of its type, written as the database stores it (e.g. an enumeration as its text) with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="value">The value, converted by the expression and parametrized</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    [OverloadResolutionPriority(1)]
    public PredicateCollection AddComparisonAnd<T>(ITypedExpression<T> expression, T value, Operator op = Operator.Equals) => AddComparison(expression, value, op, LogicalOperator.And);

    /// <summary>
    /// Adds a comparison between a typed expression and a value of its type, written as the database stores it (e.g. an enumeration as its text) with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="value">The value, converted by the expression and parametrized</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    [OverloadResolutionPriority(1)]
    public PredicateCollection AddComparisonOr<T>(ITypedExpression<T> expression, T value, Operator op = Operator.Equals) => AddComparison(expression, value, op, LogicalOperator.Or);

    /// <summary>
    /// Adds an IN or NOT IN between a typed expression and values of its type, each written as the database stores it, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="values">The values, read when the query is built: one parameter for each</param>
    /// <param name="op">In or NotIn</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparison<T>(ITypedExpression<T> expression, IEnumerable<T> values, Operator op, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        if (op is not (Operator.In or Operator.NotIn)) throw new ArgumentException("A list of values is compared with In or NotIn", nameof(op));
        ArgumentNullException.ThrowIfNull(values);
        return AddExpressionComparison(expression, values.Select(value => expression.GetDbValue(value)), op, logicalOperator);
    }

    /// <summary>
    /// Adds an IN or NOT IN between a typed expression and values of its type, each written as the database stores it with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="values">The values, read when the query is built: one parameter for each</param>
    /// <param name="op">In or NotIn</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonAnd<T>(ITypedExpression<T> expression, IEnumerable<T> values, Operator op) => AddComparison(expression, values, op, LogicalOperator.And);

    /// <summary>
    /// Adds an IN or NOT IN between a typed expression and values of its type, each written as the database stores it with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="values">The values, read when the query is built: one parameter for each</param>
    /// <param name="op">In or NotIn</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonOr<T>(ITypedExpression<T> expression, IEnumerable<T> values, Operator op) => AddComparison(expression, values, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a comparison between a typed expression and a query (e.g. <c>IN (SELECT ...)</c>, or a scalar subquery), with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="query">The query, written in parentheses</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparison<T>(ITypedExpression<T> expression, IQuery query, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And) => AddExpressionComparison(expression, query, op, logicalOperator);

    /// <summary>
    /// Adds a comparison between a typed expression and a query (e.g. <c>IN (SELECT ...)</c>, or a scalar subquery) with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="query">The query, written in parentheses</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonAnd<T>(ITypedExpression<T> expression, IQuery query, Operator op = Operator.Equals) => AddComparison(expression, query, op, LogicalOperator.And);

    /// <summary>
    /// Adds a comparison between a typed expression and a query (e.g. <c>IN (SELECT ...)</c>, or a scalar subquery) with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="query">The query, written in parentheses</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonOr<T>(ITypedExpression<T> expression, IQuery query, Operator op = Operator.Equals) => AddComparison(expression, query, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a comparison between two typed expressions of the same type (e.g. two columns of the same type), with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="other">The other expression, of the same type</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparison<T>(ITypedExpression<T> expression, ITypedExpression<T> other, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And) => AddExpressionComparison(expression, other, op, logicalOperator);

    /// <summary>
    /// Adds a comparison between two typed expressions of the same type (e.g. two columns of the same type) with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="other">The other expression, of the same type</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonAnd<T>(ITypedExpression<T> expression, ITypedExpression<T> other, Operator op = Operator.Equals) => AddComparison(expression, other, op, LogicalOperator.And);

    /// <summary>
    /// Adds a comparison between two typed expressions of the same type (e.g. two columns of the same type) with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="other">The other expression, of the same type</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonOr<T>(ITypedExpression<T> expression, ITypedExpression<T> other, Operator op = Operator.Equals) => AddComparison(expression, other, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a comparison between a typed expression and an expression without a type (e.g. <c>SqlExpression.CurrentTimestamp()</c>), written as it is, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="value">The expression compared with</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparison<T>(ITypedExpression<T> expression, IUntypedExpression value, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And) => AddExpressionComparison(expression, value, op, logicalOperator);

    /// <summary>
    /// Adds a comparison between a typed expression and an expression without a type (e.g. <c>SqlExpression.CurrentTimestamp()</c>), written as it is with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="value">The expression compared with</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonAnd<T>(ITypedExpression<T> expression, IUntypedExpression value, Operator op = Operator.Equals) => AddComparison(expression, value, op, LogicalOperator.And);

    /// <summary>
    /// Adds a comparison between a typed expression and an expression without a type (e.g. <c>SqlExpression.CurrentTimestamp()</c>), written as it is with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="value">The expression compared with</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddComparisonOr<T>(ITypedExpression<T> expression, IUntypedExpression value, Operator op = Operator.Equals) => AddComparison(expression, value, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a LIKE predicate on a typed expression, with an optional escape character, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards, parametrized</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLike<T>(ITypedExpression<T> expression, string pattern, char? escape = null, LogicalOperator logicalOperator = LogicalOperator.And) => AddLikePredicate(CreateExpressionOperand(expression), Operator.Like, pattern, escape, logicalOperator);

    /// <summary>
    /// Adds a LIKE predicate on a typed expression, with an optional escape character with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards, parametrized</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLikeAnd<T>(ITypedExpression<T> expression, string pattern, char? escape = null) => AddLike(expression, pattern, escape, LogicalOperator.And);

    /// <summary>
    /// Adds a LIKE predicate on a typed expression, with an optional escape character with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards, parametrized</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLikeOr<T>(ITypedExpression<T> expression, string pattern, char? escape = null) => AddLike(expression, pattern, escape, LogicalOperator.Or);

    /// <summary>
    /// Adds a NOT LIKE predicate on a typed expression, with an optional escape character, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards, parametrized</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLike<T>(ITypedExpression<T> expression, string pattern, char? escape = null, LogicalOperator logicalOperator = LogicalOperator.And) => AddLikePredicate(CreateExpressionOperand(expression), Operator.NotLike, pattern, escape, logicalOperator);

    /// <summary>
    /// Adds a NOT LIKE predicate on a typed expression, with an optional escape character with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards, parametrized</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLikeAnd<T>(ITypedExpression<T> expression, string pattern, char? escape = null) => AddNotLike(expression, pattern, escape, LogicalOperator.And);

    /// <summary>
    /// Adds a NOT LIKE predicate on a typed expression, with an optional escape character with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards, parametrized</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLikeOr<T>(ITypedExpression<T> expression, string pattern, char? escape = null) => AddNotLike(expression, pattern, escape, LogicalOperator.Or);

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included) on a typed expression, with bounds of its type, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="low">The lower bound, of the type of the expression, parametrized</param>
    /// <param name="high">The upper bound, of the type of the expression, parametrized</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetween<T>(ITypedExpression<T> expression, T low, T high, LogicalOperator logicalOperator = LogicalOperator.And) => Add(new BetweenPredicate(CreateExpressionOperand(expression), CreateValueOperand(expression.GetDbValue(low)), CreateValueOperand(expression.GetDbValue(high)), negated: false), logicalOperator);

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included) on a typed expression, with bounds of its type with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="low">The lower bound, of the type of the expression, parametrized</param>
    /// <param name="high">The upper bound, of the type of the expression, parametrized</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetweenAnd<T>(ITypedExpression<T> expression, T low, T high) => AddBetween(expression, low, high, LogicalOperator.And);

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included) on a typed expression, with bounds of its type with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="low">The lower bound, of the type of the expression, parametrized</param>
    /// <param name="high">The upper bound, of the type of the expression, parametrized</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetweenOr<T>(ITypedExpression<T> expression, T low, T high) => AddBetween(expression, low, high, LogicalOperator.Or);

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included) on a typed expression, with bounds of its type, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="low">The lower bound, of the type of the expression, parametrized</param>
    /// <param name="high">The upper bound, of the type of the expression, parametrized</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetween<T>(ITypedExpression<T> expression, T low, T high, LogicalOperator logicalOperator = LogicalOperator.And) => Add(new BetweenPredicate(CreateExpressionOperand(expression), CreateValueOperand(expression.GetDbValue(low)), CreateValueOperand(expression.GetDbValue(high)), negated: true), logicalOperator);

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included) on a typed expression, with bounds of its type with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="low">The lower bound, of the type of the expression, parametrized</param>
    /// <param name="high">The upper bound, of the type of the expression, parametrized</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetweenAnd<T>(ITypedExpression<T> expression, T low, T high) => AddNotBetween(expression, low, high, LogicalOperator.And);

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included) on a typed expression, with bounds of its type with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values of the expression, inferred from it</typeparam>
    /// <param name="expression">A typed expression, e.g. a column of a generated map</param>
    /// <param name="low">The lower bound, of the type of the expression, parametrized</param>
    /// <param name="high">The upper bound, of the type of the expression, parametrized</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetweenOr<T>(ITypedExpression<T> expression, T low, T high) => AddNotBetween(expression, low, high, LogicalOperator.Or);

    /// <summary>
    /// Adds an IN or NOT IN between a nullable typed expression and values of its type without nullability (e.g. an <c>int?</c> column and an <c>int[]</c>), with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="T">The .NET type of the values, without nullability</typeparam>
    /// <param name="expression">A nullable typed expression, e.g. a column of a generated map that accepts NULL</param>
    /// <param name="values">The values, read when the query is built: one parameter for each</param>
    /// <param name="op">In or NotIn</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    /// <exception cref="ArgumentException">Thrown when the operator is not In or NotIn</exception>
    public PredicateCollection AddComparison<T>(ITypedExpression<T?> expression, IEnumerable<T> values, Operator op, LogicalOperator logicalOperator = LogicalOperator.And) where T : struct => AddComparison(expression, values.Select(value => (T?)value), op, logicalOperator);

    /// <summary>
    /// Adds an IN or NOT IN between a nullable typed expression and values of its type without nullability (e.g. an <c>int?</c> column and an <c>int[]</c>) with an AND logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values, without nullability</typeparam>
    /// <param name="expression">A nullable typed expression, e.g. a column of a generated map that accepts NULL</param>
    /// <param name="values">The values, read when the query is built: one parameter for each</param>
    /// <param name="op">In or NotIn</param>
    /// <returns>The updated collection</returns>
    /// <exception cref="ArgumentException">Thrown when the operator is not In or NotIn</exception>
    public PredicateCollection AddComparisonAnd<T>(ITypedExpression<T?> expression, IEnumerable<T> values, Operator op) where T : struct => AddComparison(expression, values.Select(value => (T?)value), op, LogicalOperator.And);

    /// <summary>
    /// Adds an IN or NOT IN between a nullable typed expression and values of its type without nullability (e.g. an <c>int?</c> column and an <c>int[]</c>) with an OR logical operator
    /// </summary>
    /// <typeparam name="T">The .NET type of the values, without nullability</typeparam>
    /// <param name="expression">A nullable typed expression, e.g. a column of a generated map that accepts NULL</param>
    /// <param name="values">The values, read when the query is built: one parameter for each</param>
    /// <param name="op">In or NotIn</param>
    /// <returns>The updated collection</returns>
    /// <exception cref="ArgumentException">Thrown when the operator is not In or NotIn</exception>
    public PredicateCollection AddComparisonOr<T>(ITypedExpression<T?> expression, IEnumerable<T> values, Operator op) where T : struct => AddComparison(expression, values.Select(value => (T?)value), op, LogicalOperator.Or);

    /// <summary>
    /// Adds a nested predicate collection. Will be wrapped in parentheses.
    /// </summary>
    /// <param name="predicateCollection">The predicates to add, written in parentheses</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNested(PredicateCollection predicateCollection, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.Nested,
            LeftOperand = new PredicateOperand { Value = predicateCollection, OperandType = PredicateOperandType.Value }
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds a nested predicate collection with an AND logical operator. Will be wrapped in parentheses.
    /// </summary>
    /// <param name="predicateCollection">The predicates to add, written in parentheses</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNestedAnd(PredicateCollection predicateCollection) => AddNested(predicateCollection, LogicalOperator.And);

    /// <summary>
    /// Adds a nested predicate collection with an OR logical operator. Will be wrapped in parentheses.
    /// </summary>
    /// <param name="predicateCollection">The predicates to add, written in parentheses</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNestedOr(PredicateCollection predicateCollection) => AddNested(predicateCollection, LogicalOperator.Or);

    /// <summary>
    /// Adds a predicate to the collection with an OR logical operator
    /// </summary>
    /// <param name="predicate">The predicate to add</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddOr(IPredicate predicate) => Add(predicate, LogicalOperator.Or);

    /// <summary>
    /// Adds a raw predicate to the collection with an optional logical operator to combine it with the previous predicate. A raw predicate is a custom predicate that is not parsed or validated by the query builder and is included in the query as-is, allowing for complex or database-specific expressions that may not be supported by the structured predicate methods
    /// </summary>
    /// <param name="rawPredicate">The raw SQL condition, written as-is</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRaw(string rawPredicate, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.Raw,
            Raw = rawPredicate
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds a raw predicate to the collection with an AND logical operator. A raw predicate is a custom predicate that is not parsed or validated by the query builder and is included in the query as-is, allowing for complex or database-specific expressions that may not be supported by the structured predicate methods
    /// </summary>
    /// <param name="rawPredicate">The raw SQL condition, written as-is</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRawAnd(string rawPredicate) => AddRaw(rawPredicate, LogicalOperator.And);

    /// <summary>
    /// Adds a raw predicate to the collection with an OR logical operator. A raw predicate is a custom predicate that is not parsed or validated by the query builder and is included in the query as-is, allowing for complex or database-specific expressions that may not be supported by the structured predicate methods
    /// </summary>
    /// <param name="rawPredicate">The raw SQL condition, written as-is</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRawOr(string rawPredicate) => AddRaw(rawPredicate, LogicalOperator.Or);

    /// <summary>
    /// Adds a relation predicate to the collection with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="leftColumnName">The left column name, optionally qualified</param>
    /// <param name="rightColumnName">The right column name, optionally qualified</param>
    /// <param name="op">The comparison operator (default: Equals): a comparison, Like or NotLike</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    /// <exception cref="ArgumentException">Thrown when the operator is In, NotIn, IsNull or IsNotNull</exception>
    public PredicateCollection AddRelation(string leftColumnName, string rightColumnName, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        CheckRelationOperator(op);
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.ColumnRelation,
            LeftOperand = new PredicateOperand { ColumnName = leftColumnName, OperandType = PredicateOperandType.Column },
            Operator = op,
            RightOperand = new PredicateOperand { ColumnName = rightColumnName, OperandType = PredicateOperandType.Column }
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds a relation predicate to the collection with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="leftExpression">The left operand: a mapped column or an expression</param>
    /// <param name="rightExpression">The right operand: a mapped column or an expression</param>
    /// <param name="op">The comparison operator (default: Equals): a comparison, Like or NotLike</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    /// <exception cref="ArgumentException">Thrown when the operator is In, NotIn, IsNull or IsNotNull</exception>
    public PredicateCollection AddRelation(ISqlExpression leftExpression, ISqlExpression rightExpression, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        CheckRelationOperator(op);
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.ColumnRelation,
            LeftOperand = CreateExpressionOperand(leftExpression),
            Operator = op,
            RightOperand = CreateExpressionOperand(rightExpression)
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds a relation predicate to the collection with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="leftColumnName">The left column name, optionally qualified</param>
    /// <param name="rightExpression">The right operand: a mapped column or an expression</param>
    /// <param name="op">The comparison operator (default: Equals): a comparison, Like or NotLike</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    /// <exception cref="ArgumentException">Thrown when the operator is In, NotIn, IsNull or IsNotNull</exception>
    public PredicateCollection AddRelation(string leftColumnName, ISqlExpression rightExpression, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        CheckRelationOperator(op);
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.ColumnRelation,
            LeftOperand = new PredicateOperand { ColumnName = leftColumnName, OperandType = PredicateOperandType.Column },
            Operator = op,
            RightOperand = CreateExpressionOperand(rightExpression)
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds a relation predicate to the collection with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="leftExpression">The left operand: a mapped column or an expression</param>
    /// <param name="rightColumnName">The right column name, optionally qualified</param>
    /// <param name="op">The comparison operator (default: Equals): a comparison, Like or NotLike</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    /// <exception cref="ArgumentException">Thrown when the operator is In, NotIn, IsNull or IsNotNull</exception>
    public PredicateCollection AddRelation(ISqlExpression leftExpression, string rightColumnName, Operator op = Operator.Equals, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        CheckRelationOperator(op);
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.ColumnRelation,
            LeftOperand = CreateExpressionOperand(leftExpression),
            Operator = op,
            RightOperand = new PredicateOperand { ColumnName = rightColumnName, OperandType = PredicateOperandType.Column }
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds a relation predicate to the collection with an AND logical operator
    /// </summary>
    /// <param name="leftColumnName">The left column name, optionally qualified</param>
    /// <param name="rightColumnName">The right column name, optionally qualified</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRelationAnd(string leftColumnName, string rightColumnName, Operator op = Operator.Equals) => AddRelation(leftColumnName, rightColumnName, op, LogicalOperator.And);

    /// <summary>
    /// Adds a relation predicate to the collection with an AND logical operator
    /// </summary>
    /// <param name="leftExpression">The left operand: a mapped column or an expression</param>
    /// <param name="rightExpression">The right operand: a mapped column or an expression</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRelationAnd(ISqlExpression leftExpression, ISqlExpression rightExpression, Operator op = Operator.Equals) => AddRelation(leftExpression, rightExpression, op, LogicalOperator.And);

    /// <summary>
    /// Adds a relation predicate to the collection with an AND logical operator
    /// </summary>
    /// <param name="leftColumnName">The left column name, optionally qualified</param>
    /// <param name="rightExpression">The right operand: a mapped column or an expression</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRelationAnd(string leftColumnName, ISqlExpression rightExpression, Operator op = Operator.Equals) => AddRelation(leftColumnName, rightExpression, op, LogicalOperator.And);

    /// <summary>
    /// Adds a relation predicate to the collection with an AND logical operator
    /// </summary>
    /// <param name="leftExpression">The left operand: a mapped column or an expression</param>
    /// <param name="rightColumnName">The right column name, optionally qualified</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRelationAnd(ISqlExpression leftExpression, string rightColumnName, Operator op = Operator.Equals) => AddRelation(leftExpression, rightColumnName, op, LogicalOperator.And);

    /// <summary>
    /// Adds a relation predicate to the collection with an OR logical operator
    /// </summary>
    /// <param name="leftColumnName">The left column name, optionally qualified</param>
    /// <param name="rightColumnName">The right column name, optionally qualified</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRelationOr(string leftColumnName, string rightColumnName, Operator op = Operator.Equals) => AddRelation(leftColumnName, rightColumnName, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a relation predicate to the collection with an OR logical operator
    /// </summary>
    /// <param name="leftExpression">The left operand: a mapped column or an expression</param>
    /// <param name="rightExpression">The right operand: a mapped column or an expression</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRelationOr(ISqlExpression leftExpression, ISqlExpression rightExpression, Operator op = Operator.Equals) => AddRelation(leftExpression, rightExpression, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a relation predicate to the collection with an OR logical operator
    /// </summary>
    /// <param name="leftColumnName">The left column name, optionally qualified</param>
    /// <param name="rightExpression">The right operand: a mapped column or an expression</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRelationOr(string leftColumnName, ISqlExpression rightExpression, Operator op = Operator.Equals) => AddRelation(leftColumnName, rightExpression, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a relation predicate to the collection with an OR logical operator
    /// </summary>
    /// <param name="leftExpression">The left operand: a mapped column or an expression</param>
    /// <param name="rightColumnName">The right column name, optionally qualified</param>
    /// <param name="op">The comparison operator (default: Equals)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddRelationOr(ISqlExpression leftExpression, string rightColumnName, Operator op = Operator.Equals) => AddRelation(leftExpression, rightColumnName, op, LogicalOperator.Or);

    /// <summary>
    /// Adds a LIKE predicate, with an optional escape character (<c>LIKE @p0 ESCAPE '\\'</c>) so that the wildcards of a text searched by the user are matched as text
    /// (see <see cref="LikePattern.Escape"/>), and an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLike<TValue>(string columnName, TValue pattern, char? escape = null, LogicalOperator logicalOperator = LogicalOperator.And) => AddLikePredicate(CreateColumnOperand(columnName), Operator.Like, pattern, escape, logicalOperator);

    /// <summary>
    /// Adds a LIKE predicate with an AND logical operator
    /// </summary>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLikeAnd<TValue>(string columnName, TValue pattern, char? escape = null) => AddLike(columnName, pattern, escape, LogicalOperator.And);

    /// <summary>
    /// Adds a LIKE predicate with an OR logical operator
    /// </summary>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLikeOr<TValue>(string columnName, TValue pattern, char? escape = null) => AddLike(columnName, pattern, escape, LogicalOperator.Or);

    /// <summary>
    /// Adds a LIKE predicate, with an optional escape character (<c>LIKE @p0 ESCAPE '\\'</c>) so that the wildcards of a text searched by the user are matched as text
    /// (see <see cref="LikePattern.Escape"/>), and an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="expression">The left operand: a mapped column or an expression</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLike<TExpression, TValue>(TExpression expression, TValue pattern, char? escape = null, LogicalOperator logicalOperator = LogicalOperator.And) where TExpression : IUntypedExpression => AddLikePredicate(CreateExpressionOperand(expression), Operator.Like, pattern, escape, logicalOperator);

    /// <summary>
    /// Adds a LIKE predicate with an AND logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="expression">The left operand: a mapped column or an expression</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLikeAnd<TExpression, TValue>(TExpression expression, TValue pattern, char? escape = null) where TExpression : IUntypedExpression => AddLike(expression, pattern, escape, LogicalOperator.And);

    /// <summary>
    /// Adds a LIKE predicate with an OR logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="expression">The left operand: a mapped column or an expression</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddLikeOr<TExpression, TValue>(TExpression expression, TValue pattern, char? escape = null) where TExpression : IUntypedExpression => AddLike(expression, pattern, escape, LogicalOperator.Or);

    /// <summary>
    /// Adds a NOT LIKE predicate, with an optional escape character (<c>NOT LIKE @p0 ESCAPE '\\'</c>) so that the wildcards of a text searched by the user are matched as text
    /// (see <see cref="LikePattern.Escape"/>), and an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLike<TValue>(string columnName, TValue pattern, char? escape = null, LogicalOperator logicalOperator = LogicalOperator.And) => AddLikePredicate(CreateColumnOperand(columnName), Operator.NotLike, pattern, escape, logicalOperator);

    /// <summary>
    /// Adds a NOT LIKE predicate with an AND logical operator
    /// </summary>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLikeAnd<TValue>(string columnName, TValue pattern, char? escape = null) => AddNotLike(columnName, pattern, escape, LogicalOperator.And);

    /// <summary>
    /// Adds a NOT LIKE predicate with an OR logical operator
    /// </summary>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="columnName">The column name, optionally qualified</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLikeOr<TValue>(string columnName, TValue pattern, char? escape = null) => AddNotLike(columnName, pattern, escape, LogicalOperator.Or);

    /// <summary>
    /// Adds a NOT LIKE predicate, with an optional escape character (<c>NOT LIKE @p0 ESCAPE '\\'</c>) so that the wildcards of a text searched by the user are matched as text
    /// (see <see cref="LikePattern.Escape"/>), and an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="expression">The left operand: a mapped column or an expression</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLike<TExpression, TValue>(TExpression expression, TValue pattern, char? escape = null, LogicalOperator logicalOperator = LogicalOperator.And) where TExpression : IUntypedExpression => AddLikePredicate(CreateExpressionOperand(expression), Operator.NotLike, pattern, escape, logicalOperator);

    /// <summary>
    /// Adds a NOT LIKE predicate with an AND logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="expression">The left operand: a mapped column or an expression</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLikeAnd<TExpression, TValue>(TExpression expression, TValue pattern, char? escape = null) where TExpression : IUntypedExpression => AddNotLike(expression, pattern, escape, LogicalOperator.And);

    /// <summary>
    /// Adds a NOT LIKE predicate with an OR logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TValue">The type of the pattern</typeparam>
    /// <param name="expression">The left operand: a mapped column or an expression</param>
    /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards: parametrized, except expressions and mapped columns (written as-is)</param>
    /// <param name="escape">The escape character of the pattern, or null for none</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotLikeOr<TExpression, TValue>(TExpression expression, TValue pattern, char? escape = null) where TExpression : IUntypedExpression => AddNotLike(expression, pattern, escape, LogicalOperator.Or);

    /// <summary>
    /// Adds an IS NULL predicate on a column, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified (e.g. "u.deleted_at")</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNull(string columnName, LogicalOperator logicalOperator = LogicalOperator.And) => AddNullCheck(CreateColumnOperand(columnName), Operator.IsNull, logicalOperator);

    /// <summary>
    /// Adds an IS NULL predicate on a column with an AND logical operator
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified (e.g. "u.deleted_at")</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNullAnd(string columnName) => AddIsNull(columnName, LogicalOperator.And);

    /// <summary>
    /// Adds an IS NULL predicate on a column with an OR logical operator
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified (e.g. "u.deleted_at")</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNullOr(string columnName) => AddIsNull(columnName, LogicalOperator.Or);

    /// <summary>
    /// Adds an IS NOT NULL predicate on a column, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified (e.g. "u.deleted_at")</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNotNull(string columnName, LogicalOperator logicalOperator = LogicalOperator.And) => AddNullCheck(CreateColumnOperand(columnName), Operator.IsNotNull, logicalOperator);

    /// <summary>
    /// Adds an IS NOT NULL predicate on a column with an AND logical operator
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified (e.g. "u.deleted_at")</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNotNullAnd(string columnName) => AddIsNotNull(columnName, LogicalOperator.And);

    /// <summary>
    /// Adds an IS NOT NULL predicate on a column with an OR logical operator
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified (e.g. "u.deleted_at")</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNotNullOr(string columnName) => AddIsNotNull(columnName, LogicalOperator.Or);

    /// <summary>
    /// Adds an IS NULL predicate on a mapped column or an expression, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNull(ISqlExpression expression, LogicalOperator logicalOperator = LogicalOperator.And) => AddNullCheck(CreateExpressionOperand(expression), Operator.IsNull, logicalOperator);

    /// <summary>
    /// Adds an IS NULL predicate on a mapped column or an expression with an AND logical operator
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNullAnd(ISqlExpression expression) => AddIsNull(expression, LogicalOperator.And);

    /// <summary>
    /// Adds an IS NULL predicate on a mapped column or an expression with an OR logical operator
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNullOr(ISqlExpression expression) => AddIsNull(expression, LogicalOperator.Or);

    /// <summary>
    /// Adds an IS NOT NULL predicate on a mapped column or an expression, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNotNull(ISqlExpression expression, LogicalOperator logicalOperator = LogicalOperator.And) => AddNullCheck(CreateExpressionOperand(expression), Operator.IsNotNull, logicalOperator);

    /// <summary>
    /// Adds an IS NOT NULL predicate on a mapped column or an expression with an AND logical operator
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNotNullAnd(ISqlExpression expression) => AddIsNotNull(expression, LogicalOperator.And);

    /// <summary>
    /// Adds an IS NOT NULL predicate on a mapped column or an expression with an OR logical operator
    /// </summary>
    /// <param name="expression">A mapped column or an expression</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddIsNotNullOr(ISqlExpression expression) => AddIsNotNull(expression, LogicalOperator.Or);

    /// <summary>
    /// Adds an EXISTS predicate on a subquery, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="subquery">The subquery</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddExists(IQuery subquery, LogicalOperator logicalOperator = LogicalOperator.And) => Add(new ExistsPredicate(subquery, negated: false), logicalOperator);

    /// <summary>
    /// Adds an EXISTS predicate on a subquery with an AND logical operator
    /// </summary>
    /// <param name="subquery">The subquery</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddExistsAnd(IQuery subquery) => AddExists(subquery, LogicalOperator.And);

    /// <summary>
    /// Adds an EXISTS predicate on a subquery with an OR logical operator
    /// </summary>
    /// <param name="subquery">The subquery</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddExistsOr(IQuery subquery) => AddExists(subquery, LogicalOperator.Or);

    /// <summary>
    /// Adds a NOT EXISTS predicate on a subquery, with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <param name="subquery">The subquery</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotExists(IQuery subquery, LogicalOperator logicalOperator = LogicalOperator.And) => Add(new ExistsPredicate(subquery, negated: true), logicalOperator);

    /// <summary>
    /// Adds a NOT EXISTS predicate on a subquery with an AND logical operator
    /// </summary>
    /// <param name="subquery">The subquery</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotExistsAnd(IQuery subquery) => AddNotExists(subquery, LogicalOperator.And);

    /// <summary>
    /// Adds a NOT EXISTS predicate on a subquery with an OR logical operator
    /// </summary>
    /// <param name="subquery">The subquery</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotExistsOr(IQuery subquery) => AddNotExists(subquery, LogicalOperator.Or);

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included), with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="columnName">The column name, optionally qualified (e.g. "o.created_at")</param>
    /// <param name="low">The lower bound, parametrized (a mapped column is written as a column)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column is written as a column)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetween<TLow, THigh>(string columnName, TLow low, THigh high, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        ThrowIfOperator(low, nameof(low));
        ThrowIfOperator(high, nameof(high));
        return Add(new BetweenPredicate(CreateColumnOperand(columnName), CreateValueOperand(low), CreateValueOperand(high), negated: false), logicalOperator);
    }

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included) with an AND logical operator
    /// </summary>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="columnName">The column name, optionally qualified (e.g. "o.created_at")</param>
    /// <param name="low">The lower bound, parametrized (a mapped column is written as a column)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column is written as a column)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetweenAnd<TLow, THigh>(string columnName, TLow low, THigh high) => AddBetween(columnName, low, high, LogicalOperator.And);

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included) with an OR logical operator
    /// </summary>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="columnName">The column name, optionally qualified (e.g. "o.created_at")</param>
    /// <param name="low">The lower bound, parametrized (a mapped column is written as a column)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column is written as a column)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetweenOr<TLow, THigh>(string columnName, TLow low, THigh high) => AddBetween(columnName, low, high, LogicalOperator.Or);

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included), with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="low">The lower bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetween<TExpression, TLow, THigh>(TExpression expression, TLow low, THigh high, LogicalOperator logicalOperator = LogicalOperator.And) where TExpression : IUntypedExpression
    {
        ThrowIfOperator(low, nameof(low));
        ThrowIfOperator(high, nameof(high));
        return Add(new BetweenPredicate(CreateExpressionOperand(expression), CreateValueOperand(low), CreateValueOperand(high), negated: false), logicalOperator);
    }

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included) with an AND logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="low">The lower bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetweenAnd<TExpression, TLow, THigh>(TExpression expression, TLow low, THigh high) where TExpression : IUntypedExpression => AddBetween(expression, low, high, LogicalOperator.And);

    /// <summary>
    /// Adds a BETWEEN predicate (bounds included) with an OR logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="low">The lower bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddBetweenOr<TExpression, TLow, THigh>(TExpression expression, TLow low, THigh high) where TExpression : IUntypedExpression => AddBetween(expression, low, high, LogicalOperator.Or);

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included), with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="columnName">The column name, optionally qualified (e.g. "o.created_at")</param>
    /// <param name="low">The lower bound, parametrized (a mapped column is written as a column)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column is written as a column)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetween<TLow, THigh>(string columnName, TLow low, THigh high, LogicalOperator logicalOperator = LogicalOperator.And)
    {
        ThrowIfOperator(low, nameof(low));
        ThrowIfOperator(high, nameof(high));
        return Add(new BetweenPredicate(CreateColumnOperand(columnName), CreateValueOperand(low), CreateValueOperand(high), negated: true), logicalOperator);
    }

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included) with an AND logical operator
    /// </summary>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="columnName">The column name, optionally qualified (e.g. "o.created_at")</param>
    /// <param name="low">The lower bound, parametrized (a mapped column is written as a column)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column is written as a column)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetweenAnd<TLow, THigh>(string columnName, TLow low, THigh high) => AddNotBetween(columnName, low, high, LogicalOperator.And);

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included) with an OR logical operator
    /// </summary>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="columnName">The column name, optionally qualified (e.g. "o.created_at")</param>
    /// <param name="low">The lower bound, parametrized (a mapped column is written as a column)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column is written as a column)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetweenOr<TLow, THigh>(string columnName, TLow low, THigh high) => AddNotBetween(columnName, low, high, LogicalOperator.Or);

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included), with an optional logical operator to combine it with the previous predicate
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="low">The lower bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetween<TExpression, TLow, THigh>(TExpression expression, TLow low, THigh high, LogicalOperator logicalOperator = LogicalOperator.And) where TExpression : IUntypedExpression
    {
        ThrowIfOperator(low, nameof(low));
        ThrowIfOperator(high, nameof(high));
        return Add(new BetweenPredicate(CreateExpressionOperand(expression), CreateValueOperand(low), CreateValueOperand(high), negated: true), logicalOperator);
    }

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included) with an AND logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="low">The lower bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetweenAnd<TExpression, TLow, THigh>(TExpression expression, TLow low, THigh high) where TExpression : IUntypedExpression => AddNotBetween(expression, low, high, LogicalOperator.And);

    /// <summary>
    /// Adds a NOT BETWEEN predicate (bounds included) with an OR logical operator
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression, without a .NET type: the typed columns of the generated maps use the typed overload, which checks the value</typeparam>
    /// <typeparam name="TLow">The type of the lower bound</typeparam>
    /// <typeparam name="THigh">The type of the upper bound</typeparam>
    /// <param name="expression">A mapped column or an expression</param>
    /// <param name="low">The lower bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <param name="high">The upper bound, parametrized (a mapped column or an expression is written as-is)</param>
    /// <returns>The updated collection</returns>
    public PredicateCollection AddNotBetweenOr<TExpression, TLow, THigh>(TExpression expression, TLow low, THigh high) where TExpression : IUntypedExpression => AddNotBetween(expression, low, high, LogicalOperator.Or);

    /// <summary>
    /// Refuses the operators that do not compare two columns: IN and NOT IN need a list or a query, IS NULL and IS NOT NULL have no second operand
    /// </summary>
    /// <param name="op">The operator of the relation</param>
    /// <exception cref="ArgumentException">Thrown when the operator is In, NotIn, IsNull or IsNotNull</exception>
    private static void CheckRelationOperator(Operator op)
    {
        if (op is Operator.In or Operator.NotIn or Operator.IsNull or Operator.IsNotNull) throw new ArgumentException($"A relation between two columns cannot use {op}: use AddComparison with a list or a query for IN, AddIsNull or AddIsNotNull for NULL", nameof(op));
    }

    /// <summary>
    /// Adds a LIKE or NOT LIKE predicate, with its escape character
    /// </summary>
    /// <param name="operand">The left operand</param>
    /// <param name="op">LIKE or NOT LIKE</param>
    /// <param name="pattern">The pattern</param>
    /// <param name="escape">The escape character, or null for none</param>
    /// <param name="logicalOperator">The logical operator combining the predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    private PredicateCollection AddLikePredicate(PredicateOperand operand, Operator op, object? pattern, char? escape, LogicalOperator logicalOperator)
    {
        ThrowIfOperator(pattern, nameof(pattern));
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.Comparison,
            LeftOperand = operand,
            Operator = op,
            RightOperand = CreateValueOperand(pattern),
            Escape = escape
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Adds an IS NULL / IS NOT NULL predicate (no right operand)
    /// </summary>
    /// <param name="operand">The operand checked</param>
    /// <param name="op">IS NULL or IS NOT NULL</param>
    /// <param name="logicalOperator">The logical operator combining the predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    private PredicateCollection AddNullCheck(PredicateOperand operand, Operator op, LogicalOperator logicalOperator)
    {
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.Comparison,
            LeftOperand = operand,
            Operator = op
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Creates a column operand from a column name
    /// </summary>
    private static PredicateOperand CreateColumnOperand(string columnName) => new() { ColumnName = columnName, OperandType = PredicateOperandType.Column };

    /// <summary>
    /// Creates an operand for a value: an expression (mapped columns included) is written as-is, so it works even when the overload
    /// resolution picks the value-value comparison (e.g. with a concrete expression type), anything else as a value
    /// </summary>
    private static PredicateOperand CreateValueOperand(object? value) => value switch
    {
        ISqlExpression expression => CreateExpressionOperand(expression),
        _ => new() { Value = value, OperandType = PredicateOperandType.Value }
    };

    /// <summary>
    /// Creates an operand from an SQL expression
    /// </summary>
    private static PredicateOperand CreateExpressionOperand(ISqlExpression expression) => new() { Expression = expression, OperandType = PredicateOperandType.Expression };

    /// <summary>
    /// Adds a comparison between an expression and a value, a list, a query or another expression, for the typed and the untyped overloads
    /// </summary>
    /// <param name="expression">The left operand</param>
    /// <param name="value">The right operand: a value or a list, parametrized, or an expression or a query, written as it is</param>
    /// <param name="op">The comparison operator</param>
    /// <param name="logicalOperator">The logical operator combining this predicate with the previous one</param>
    /// <returns>The updated collection</returns>
    internal PredicateCollection AddExpressionComparison(ISqlExpression expression, object? value, Operator op, LogicalOperator logicalOperator)
    {
        ThrowIfOperator(value, nameof(value));
        _linkedPredicates.Add(new LinkedPredicate(new Predicate
        {
            PredicateType = PredicateType.Comparison,
            LeftOperand = CreateExpressionOperand(expression),
            Operator = op,
            RightOperand = CreateValueOperand(value)
        }, logicalOperator));
        return this;
    }

    /// <summary>
    /// Guards against an <see cref="Operator"/> passed where a value is expected (e.g. <c>AddComparison("x", Operator.IsNull)</c>),
    /// which would otherwise compile and compare the column with the enum value
    /// </summary>
    private static void ThrowIfOperator(object? value, string paramName)
    {
        if (value is Operator) throw new ArgumentException("An Operator was passed as a value: the operator goes after the values (e.g. AddComparison(\"total\", 100, Operator.GreaterThan)); for NULL checks use AddIsNull/AddIsNotNull", paramName);
    }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        bool firstPredicate = true;
        foreach (var linkedPredicate in _linkedPredicates)
        {
            if (!firstPredicate) ctx.Sql.Append(' ').Append(linkedPredicate.LogicalOperator == LogicalOperator.And ? "AND" : "OR").Append(' ');
            //scrivo tra parentesi una collezione aggiunta con Add che ha più condizioni, altrimenti la precedenza di AND su OR ne cambierebbe il significato
            if (linkedPredicate.Predicate is PredicateCollection { LinkedPredicates.Count: > 1 } collection)
            {
                ctx.Sql.Append('(');
                collection.AppendTo(ctx);
                ctx.Sql.Append(')');
            }
            else
            {
                linkedPredicate.Predicate.AppendQueryStub(ctx);
            }
            firstPredicate = false;
        }
    }
}