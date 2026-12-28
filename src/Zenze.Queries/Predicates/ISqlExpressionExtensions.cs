using Zenze.Queries.Expressions;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Provides the NULL checks of the columns and expressions, named after the SQL operators: <c>o.DeletedAt.IsNull()</c>.
/// Each condition is a new <see cref="PredicateCollection"/>, to pass to <c>Where</c>, to complete with the <c>Add...</c> methods or to add to a parent collection; the column or expression does not change
/// </summary>
public static class ISqlExpressionExtensions
{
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
