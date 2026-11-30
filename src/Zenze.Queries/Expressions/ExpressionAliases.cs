using System;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Gives a column or an expression the alias it takes in a SELECT
/// </summary>
public static class ExpressionAliases
{
    extension(ISqlExpression expression)
    {
        /// <summary>
        /// Creates the column or expression with an alias, for the columns of a SELECT (e.g. <c>Query.Select(o.Id, o.Total.As("amount"))</c>);
        /// the column or expression itself does not change, and an alias given again replaces the previous one
        /// </summary>
        /// <param name="alias">The alias</param>
        /// <returns>A new object with the column or expression and the alias</returns>
        /// <exception cref="ArgumentException">Thrown when the alias is empty</exception>
        public AliasedExpression As(string alias) => String.IsNullOrWhiteSpace(alias) ? throw new ArgumentException("The alias cannot be empty", nameof(alias)) : new AliasedExpression(expression is AliasedExpression aliased ? aliased.Expression : expression, alias);
    }
}
