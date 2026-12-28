using Zenze.Queries.Expressions;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Provides the conditions of the columns and expressions without a .NET type, named after the SQL operators: <c>SqlExpression.Column("o.total").GreaterThan(100)</c>.
/// Each condition is a new <see cref="PredicateCollection"/>, to pass to <c>Where</c>, to complete with the <c>Add...</c> methods or to add to a parent collection; the column or expression does not change
/// </summary>
public static class IUntypedExpressionExtensions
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
}
