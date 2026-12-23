using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Zenze.Queries.Expressions;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Creates conditions starting from a column or an expression, named after the SQL operators: <c>o.Status.EqualTo("paid")</c>, <c>o.Total.GreaterThan(100)</c>, <c>o.Id.In(ids)</c>.
/// Each one returns a new <see cref="PredicateCollection"/>, to pass to <c>Where</c>, to complete with the <c>Add...</c> methods or to add to a parent collection with <see cref="PredicateCollection.Add(IPredicate, LogicalOperator)"/>; the column or expression does not change.
/// </summary>
public static class ExpressionConditions
{
    /// <summary>
    /// Provides the conditions of a column or expression without a type (a column by name, a function, an operation): the values can be of any type, checked by the database
    /// </summary>
    /// <typeparam name="TExpression">The type of the expression</typeparam>
    /// <param name="expression">The column or expression</param>
    extension<TExpression>(TExpression expression) where TExpression : IUntypedExpression
    {
        /// <summary>
        /// Creates the condition that the column or expression is equal to a value (<c>=</c>)
        /// </summary>
        /// <typeparam name="TValue">The type of the value</typeparam>
        /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection EqualTo<TValue>(TValue value) => new PredicateCollection().AddComparison(expression, value, Operator.Equals);

        /// <summary>
        /// Creates the condition that the column or expression is not equal to a value (<c>&lt;&gt;</c>)
        /// </summary>
        /// <typeparam name="TValue">The type of the value</typeparam>
        /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotEqualTo<TValue>(TValue value) => new PredicateCollection().AddComparison(expression, value, Operator.NotEquals);

        /// <summary>
        /// Creates the condition that the column or expression is greater than a value (<c>&gt;</c>)
        /// </summary>
        /// <typeparam name="TValue">The type of the value</typeparam>
        /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThan<TValue>(TValue value) => new PredicateCollection().AddComparison(expression, value, Operator.GreaterThan);

        /// <summary>
        /// Creates the condition that the column or expression is greater than or equal to a value (<c>&gt;=</c>)
        /// </summary>
        /// <typeparam name="TValue">The type of the value</typeparam>
        /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThanOrEqualTo<TValue>(TValue value) => new PredicateCollection().AddComparison(expression, value, Operator.GreaterThanOrEqual);

        /// <summary>
        /// Creates the condition that the column or expression is less than a value (<c>&lt;</c>)
        /// </summary>
        /// <typeparam name="TValue">The type of the value</typeparam>
        /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThan<TValue>(TValue value) => new PredicateCollection().AddComparison(expression, value, Operator.LessThan);

        /// <summary>
        /// Creates the condition that the column or expression is less than or equal to a value (<c>&lt;=</c>)
        /// </summary>
        /// <typeparam name="TValue">The type of the value</typeparam>
        /// <param name="value">The value: parametrized, except expressions and mapped columns (written as-is) and queries (written as subqueries)</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThanOrEqualTo<TValue>(TValue value) => new PredicateCollection().AddComparison(expression, value, Operator.LessThanOrEqual);

        /// <summary>
        /// Creates the condition that the column or expression is one of a list of values, or of the rows of a query (<c>IN</c>); an empty list is a condition always false
        /// </summary>
        /// <typeparam name="TValues">The type of the values</typeparam>
        /// <param name="values">The values, one parameter each, or a query, written as a subquery</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection In<TValues>(TValues values) => new PredicateCollection().AddComparison(expression, values, Operator.In);

        /// <summary>
        /// Creates the condition that the column or expression is none of a list of values, or of the rows of a query (<c>NOT IN</c>); an empty list is a condition always true
        /// </summary>
        /// <typeparam name="TValues">The type of the values</typeparam>
        /// <param name="values">The values, one parameter each, or a query, written as a subquery</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotIn<TValues>(TValues values) => new PredicateCollection().AddComparison(expression, values, Operator.NotIn);

        /// <summary>
        /// Creates the condition that the column or expression matches a pattern (<c>LIKE</c>), with an optional escape character (see <see cref="LikePattern.Escape"/>)
        /// </summary>
        /// <typeparam name="TValue">The type of the pattern</typeparam>
        /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards</param>
        /// <param name="escape">The escape character of the pattern, or null for none</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection Like<TValue>(TValue pattern, char? escape = null) => new PredicateCollection().AddLike(expression, pattern, escape);

        /// <summary>
        /// Creates the condition that the column or expression does not match a pattern (<c>NOT LIKE</c>), with an optional escape character (see <see cref="LikePattern.Escape"/>)
        /// </summary>
        /// <typeparam name="TValue">The type of the pattern</typeparam>
        /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards</param>
        /// <param name="escape">The escape character of the pattern, or null for none</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotLike<TValue>(TValue pattern, char? escape = null) => new PredicateCollection().AddNotLike(expression, pattern, escape);

        /// <summary>
        /// Creates the condition that the column or expression is between two bounds, included (<c>BETWEEN</c>)
        /// </summary>
        /// <typeparam name="TLow">The type of the lower bound</typeparam>
        /// <typeparam name="THigh">The type of the upper bound</typeparam>
        /// <param name="low">The lower bound</param>
        /// <param name="high">The upper bound</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection Between<TLow, THigh>(TLow low, THigh high) => new PredicateCollection().AddBetween(expression, low, high);

        /// <summary>
        /// Creates the condition that the column or expression is not between two bounds (<c>NOT BETWEEN</c>)
        /// </summary>
        /// <typeparam name="TLow">The type of the lower bound</typeparam>
        /// <typeparam name="THigh">The type of the upper bound</typeparam>
        /// <param name="low">The lower bound</param>
        /// <param name="high">The upper bound</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotBetween<TLow, THigh>(TLow low, THigh high) => new PredicateCollection().AddNotBetween(expression, low, high);
    }

    /// <summary>
    /// Provides the conditions of a typed column or expression (e.g. a column of a generated map): the values must have its type, so another type is a compile error
    /// </summary>
    /// <typeparam name="T">The .NET type of the values</typeparam>
    /// <param name="expression">The typed column or expression</param>
    extension<T>(ITypedExpression<T> expression)
    {
        /// <summary>
        /// Creates the condition that the typed column or expression is equal to a value of its type (<c>=</c>), written as the database stores it
        /// </summary>
        /// <param name="value">The value, converted by the column (e.g. an enumeration to its text) and parametrized</param>
        /// <returns>A new collection with the condition</returns>
        [OverloadResolutionPriority(1)]
        public PredicateCollection EqualTo(T value) => new PredicateCollection().AddComparison(expression, value, Operator.Equals);

        /// <summary>
        /// Creates the condition that the typed column or expression is equal to another one of the same type (<c>=</c>), e.g. another column
        /// </summary>
        /// <param name="other">The other expression, of the same type</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection EqualTo(ITypedExpression<T> other) => new PredicateCollection().AddComparison(expression, other, Operator.Equals);

        /// <summary>
        /// Creates the condition that the typed column or expression is equal to an expression without a type (<c>=</c>), e.g. <c>SqlExpression.CurrentTimestamp()</c>
        /// </summary>
        /// <param name="value">The expression, written as it is</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection EqualTo(IUntypedExpression value) => new PredicateCollection().AddComparison(expression, value, Operator.Equals);

        /// <summary>
        /// Creates the condition that the typed column or expression is equal to the value of a query (<c>=</c>), written as a subquery
        /// </summary>
        /// <param name="query">The query, which returns one value</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection EqualTo(IQuery query) => new PredicateCollection().AddComparison(expression, query, Operator.Equals);

        /// <summary>
        /// Creates the condition that the typed column or expression is not equal to a value of its type (<c>&lt;&gt;</c>), written as the database stores it
        /// </summary>
        /// <param name="value">The value, converted by the column (e.g. an enumeration to its text) and parametrized</param>
        /// <returns>A new collection with the condition</returns>
        [OverloadResolutionPriority(1)]
        public PredicateCollection NotEqualTo(T value) => new PredicateCollection().AddComparison(expression, value, Operator.NotEquals);

        /// <summary>
        /// Creates the condition that the typed column or expression is not equal to another one of the same type (<c>&lt;&gt;</c>), e.g. another column
        /// </summary>
        /// <param name="other">The other expression, of the same type</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotEqualTo(ITypedExpression<T> other) => new PredicateCollection().AddComparison(expression, other, Operator.NotEquals);

        /// <summary>
        /// Creates the condition that the typed column or expression is not equal to an expression without a type (<c>&lt;&gt;</c>), e.g. <c>SqlExpression.CurrentTimestamp()</c>
        /// </summary>
        /// <param name="value">The expression, written as it is</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotEqualTo(IUntypedExpression value) => new PredicateCollection().AddComparison(expression, value, Operator.NotEquals);

        /// <summary>
        /// Creates the condition that the typed column or expression is not equal to the value of a query (<c>&lt;&gt;</c>), written as a subquery
        /// </summary>
        /// <param name="query">The query, which returns one value</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotEqualTo(IQuery query) => new PredicateCollection().AddComparison(expression, query, Operator.NotEquals);

        /// <summary>
        /// Creates the condition that the typed column or expression is greater than a value of its type (<c>&gt;</c>), written as the database stores it
        /// </summary>
        /// <param name="value">The value, converted by the column (e.g. an enumeration to its text) and parametrized</param>
        /// <returns>A new collection with the condition</returns>
        [OverloadResolutionPriority(1)]
        public PredicateCollection GreaterThan(T value) => new PredicateCollection().AddComparison(expression, value, Operator.GreaterThan);

        /// <summary>
        /// Creates the condition that the typed column or expression is greater than another one of the same type (<c>&gt;</c>), e.g. another column
        /// </summary>
        /// <param name="other">The other expression, of the same type</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThan(ITypedExpression<T> other) => new PredicateCollection().AddComparison(expression, other, Operator.GreaterThan);

        /// <summary>
        /// Creates the condition that the typed column or expression is greater than an expression without a type (<c>&gt;</c>), e.g. <c>SqlExpression.CurrentTimestamp()</c>
        /// </summary>
        /// <param name="value">The expression, written as it is</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThan(IUntypedExpression value) => new PredicateCollection().AddComparison(expression, value, Operator.GreaterThan);

        /// <summary>
        /// Creates the condition that the typed column or expression is greater than the value of a query (<c>&gt;</c>), written as a subquery
        /// </summary>
        /// <param name="query">The query, which returns one value</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThan(IQuery query) => new PredicateCollection().AddComparison(expression, query, Operator.GreaterThan);

        /// <summary>
        /// Creates the condition that the typed column or expression is greater than or equal to a value of its type (<c>&gt;=</c>), written as the database stores it
        /// </summary>
        /// <param name="value">The value, converted by the column (e.g. an enumeration to its text) and parametrized</param>
        /// <returns>A new collection with the condition</returns>
        [OverloadResolutionPriority(1)]
        public PredicateCollection GreaterThanOrEqualTo(T value) => new PredicateCollection().AddComparison(expression, value, Operator.GreaterThanOrEqual);

        /// <summary>
        /// Creates the condition that the typed column or expression is greater than or equal to another one of the same type (<c>&gt;=</c>), e.g. another column
        /// </summary>
        /// <param name="other">The other expression, of the same type</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThanOrEqualTo(ITypedExpression<T> other) => new PredicateCollection().AddComparison(expression, other, Operator.GreaterThanOrEqual);

        /// <summary>
        /// Creates the condition that the typed column or expression is greater than or equal to an expression without a type (<c>&gt;=</c>), e.g. <c>SqlExpression.CurrentTimestamp()</c>
        /// </summary>
        /// <param name="value">The expression, written as it is</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThanOrEqualTo(IUntypedExpression value) => new PredicateCollection().AddComparison(expression, value, Operator.GreaterThanOrEqual);

        /// <summary>
        /// Creates the condition that the typed column or expression is greater than or equal to the value of a query (<c>&gt;=</c>), written as a subquery
        /// </summary>
        /// <param name="query">The query, which returns one value</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThanOrEqualTo(IQuery query) => new PredicateCollection().AddComparison(expression, query, Operator.GreaterThanOrEqual);

        /// <summary>
        /// Creates the condition that the typed column or expression is less than a value of its type (<c>&lt;</c>), written as the database stores it
        /// </summary>
        /// <param name="value">The value, converted by the column (e.g. an enumeration to its text) and parametrized</param>
        /// <returns>A new collection with the condition</returns>
        [OverloadResolutionPriority(1)]
        public PredicateCollection LessThan(T value) => new PredicateCollection().AddComparison(expression, value, Operator.LessThan);

        /// <summary>
        /// Creates the condition that the typed column or expression is less than another one of the same type (<c>&lt;</c>), e.g. another column
        /// </summary>
        /// <param name="other">The other expression, of the same type</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThan(ITypedExpression<T> other) => new PredicateCollection().AddComparison(expression, other, Operator.LessThan);

        /// <summary>
        /// Creates the condition that the typed column or expression is less than an expression without a type (<c>&lt;</c>), e.g. <c>SqlExpression.CurrentTimestamp()</c>
        /// </summary>
        /// <param name="value">The expression, written as it is</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThan(IUntypedExpression value) => new PredicateCollection().AddComparison(expression, value, Operator.LessThan);

        /// <summary>
        /// Creates the condition that the typed column or expression is less than the value of a query (<c>&lt;</c>), written as a subquery
        /// </summary>
        /// <param name="query">The query, which returns one value</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThan(IQuery query) => new PredicateCollection().AddComparison(expression, query, Operator.LessThan);

        /// <summary>
        /// Creates the condition that the typed column or expression is less than or equal to a value of its type (<c>&lt;=</c>), written as the database stores it
        /// </summary>
        /// <param name="value">The value, converted by the column (e.g. an enumeration to its text) and parametrized</param>
        /// <returns>A new collection with the condition</returns>
        [OverloadResolutionPriority(1)]
        public PredicateCollection LessThanOrEqualTo(T value) => new PredicateCollection().AddComparison(expression, value, Operator.LessThanOrEqual);

        /// <summary>
        /// Creates the condition that the typed column or expression is less than or equal to another one of the same type (<c>&lt;=</c>), e.g. another column
        /// </summary>
        /// <param name="other">The other expression, of the same type</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThanOrEqualTo(ITypedExpression<T> other) => new PredicateCollection().AddComparison(expression, other, Operator.LessThanOrEqual);

        /// <summary>
        /// Creates the condition that the typed column or expression is less than or equal to an expression without a type (<c>&lt;=</c>), e.g. <c>SqlExpression.CurrentTimestamp()</c>
        /// </summary>
        /// <param name="value">The expression, written as it is</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThanOrEqualTo(IUntypedExpression value) => new PredicateCollection().AddComparison(expression, value, Operator.LessThanOrEqual);

        /// <summary>
        /// Creates the condition that the typed column or expression is less than or equal to the value of a query (<c>&lt;=</c>), written as a subquery
        /// </summary>
        /// <param name="query">The query, which returns one value</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThanOrEqualTo(IQuery query) => new PredicateCollection().AddComparison(expression, query, Operator.LessThanOrEqual);

        /// <summary>
        /// Creates the condition that the typed column or expression is one of a list of values of its type (<c>IN</c>), each written as the database stores it;
        /// an empty list is a condition always false
        /// </summary>
        /// <param name="values">The values, read when the query is built: one parameter each</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection In(IEnumerable<T> values) => new PredicateCollection().AddComparison(expression, values, Operator.In);

        /// <summary>
        /// Creates the condition that the typed column or expression is one of the rows of a query (<c>IN</c>), written as a subquery
        /// </summary>
        /// <param name="query">The query</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection In(IQuery query) => new PredicateCollection().AddComparison(expression, query, Operator.In);

        /// <summary>
        /// Creates the condition that the typed column or expression is none of a list of values of its type (<c>NOT IN</c>), each written as the database stores it;
        /// an empty list is a condition always true
        /// </summary>
        /// <param name="values">The values, read when the query is built: one parameter each</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotIn(IEnumerable<T> values) => new PredicateCollection().AddComparison(expression, values, Operator.NotIn);

        /// <summary>
        /// Creates the condition that the typed column or expression is none of the rows of a query (<c>NOT IN</c>), written as a subquery
        /// </summary>
        /// <param name="query">The query</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotIn(IQuery query) => new PredicateCollection().AddComparison(expression, query, Operator.NotIn);

        /// <summary>
        /// Creates the condition that the typed column or expression matches a pattern (<c>LIKE</c>), with an optional escape character (see <see cref="LikePattern.Escape"/>)
        /// </summary>
        /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards</param>
        /// <param name="escape">The escape character of the pattern, or null for none</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection Like(string pattern, char? escape = null) => new PredicateCollection().AddLike(expression, pattern, escape);

        /// <summary>
        /// Creates the condition that the typed column or expression does not match a pattern (<c>NOT LIKE</c>), with an optional escape character (see <see cref="LikePattern.Escape"/>)
        /// </summary>
        /// <param name="pattern">The pattern, with <c>%</c> and <c>_</c> as wildcards</param>
        /// <param name="escape">The escape character of the pattern, or null for none</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotLike(string pattern, char? escape = null) => new PredicateCollection().AddNotLike(expression, pattern, escape);

        /// <summary>
        /// Creates the condition that the typed column or expression is between two bounds of its type, included (<c>BETWEEN</c>)
        /// </summary>
        /// <param name="low">The lower bound</param>
        /// <param name="high">The upper bound</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection Between(T low, T high) => new PredicateCollection().AddBetween(expression, low, high);

        /// <summary>
        /// Creates the condition that the typed column or expression is not between two bounds of its type, included (<c>NOT BETWEEN</c>)
        /// </summary>
        /// <param name="low">The lower bound</param>
        /// <param name="high">The upper bound</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotBetween(T low, T high) => new PredicateCollection().AddNotBetween(expression, low, high);
    }

    /// <summary>
    /// Provides the conditions between a nullable typed column or expression and values or columns of its type without nullability (e.g. an <c>int?</c> foreign key and an <c>int</c> key)
    /// </summary>
    /// <typeparam name="T">The .NET type of the values, without nullability</typeparam>
    /// <param name="expression">The nullable typed column or expression</param>
    extension<T>(ITypedExpression<T?> expression) where T : struct
    {
        /// <summary>
        /// Creates the condition (<c>=</c>) between the nullable typed column or expression and another one of its type without nullability
        /// </summary>
        /// <param name="other">The other expression</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection EqualTo(ITypedExpression<T> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.Equals, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&lt;&gt;</c>) between the nullable typed column or expression and another one of its type without nullability
        /// </summary>
        /// <param name="other">The other expression</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotEqualTo(ITypedExpression<T> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.NotEquals, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&gt;</c>) between the nullable typed column or expression and another one of its type without nullability
        /// </summary>
        /// <param name="other">The other expression</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThan(ITypedExpression<T> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.GreaterThan, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&gt;=</c>) between the nullable typed column or expression and another one of its type without nullability
        /// </summary>
        /// <param name="other">The other expression</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThanOrEqualTo(ITypedExpression<T> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.GreaterThanOrEqual, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&lt;</c>) between the nullable typed column or expression and another one of its type without nullability
        /// </summary>
        /// <param name="other">The other expression</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThan(ITypedExpression<T> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.LessThan, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&lt;=</c>) between the nullable typed column or expression and another one of its type without nullability
        /// </summary>
        /// <param name="other">The other expression</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThanOrEqualTo(ITypedExpression<T> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.LessThanOrEqual, LogicalOperator.And);

        /// <summary>
        /// Creates the condition that the nullable typed column or expression is one of a list of values of its type without nullability (e.g. an <c>int[]</c>)
        /// </summary>
        /// <param name="values">The values, read when the query is built: one parameter each</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection In(IEnumerable<T> values) => new PredicateCollection().AddComparison(expression, values, Operator.In);

        /// <summary>
        /// Creates the condition that the nullable typed column or expression is none of a list of values of its type without nullability (e.g. an <c>int[]</c>)
        /// </summary>
        /// <param name="values">The values, read when the query is built: one parameter each</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotIn(IEnumerable<T> values) => new PredicateCollection().AddComparison(expression, values, Operator.NotIn);
    }

    /// <summary>
    /// Provides the conditions between a typed column or expression and a nullable one of the same type (e.g. an <c>int</c> key and an <c>int?</c> foreign key)
    /// </summary>
    /// <typeparam name="T">The .NET type of the values</typeparam>
    /// <param name="expression">The typed column or expression</param>
    extension<T>(ITypedExpression<T> expression) where T : struct
    {
        /// <summary>
        /// Creates the condition (<c>=</c>) between the typed column or expression and a nullable one of the same type
        /// </summary>
        /// <param name="other">The other expression, nullable</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection EqualTo(ITypedExpression<T?> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.Equals, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&lt;&gt;</c>) between the typed column or expression and a nullable one of the same type
        /// </summary>
        /// <param name="other">The other expression, nullable</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection NotEqualTo(ITypedExpression<T?> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.NotEquals, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&gt;</c>) between the typed column or expression and a nullable one of the same type
        /// </summary>
        /// <param name="other">The other expression, nullable</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThan(ITypedExpression<T?> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.GreaterThan, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&gt;=</c>) between the typed column or expression and a nullable one of the same type
        /// </summary>
        /// <param name="other">The other expression, nullable</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection GreaterThanOrEqualTo(ITypedExpression<T?> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.GreaterThanOrEqual, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&lt;</c>) between the typed column or expression and a nullable one of the same type
        /// </summary>
        /// <param name="other">The other expression, nullable</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThan(ITypedExpression<T?> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.LessThan, LogicalOperator.And);

        /// <summary>
        /// Creates the condition (<c>&lt;=</c>) between the typed column or expression and a nullable one of the same type
        /// </summary>
        /// <param name="other">The other expression, nullable</param>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection LessThanOrEqualTo(ITypedExpression<T?> other) => new PredicateCollection().AddExpressionComparison(expression, other, Operator.LessThanOrEqual, LogicalOperator.And);
    }

    /// <summary>
    /// Provides the NULL checks, on any column or expression
    /// </summary>
    /// <param name="expression">The column or expression</param>
    extension(ISqlExpression expression)
    {
        /// <summary>
        /// Creates the condition <c>IS NULL</c> on the column or expression
        /// </summary>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection IsNull() => new PredicateCollection().AddIsNull(expression);

        /// <summary>
        /// Creates the condition <c>IS NOT NULL</c> on the column or expression
        /// </summary>
        /// <returns>A new collection with the condition</returns>
        public PredicateCollection IsNotNull() => new PredicateCollection().AddIsNotNull(expression);
    }
}
