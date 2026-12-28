using System;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Provides the alias and the .NET type of the columns and expressions
/// </summary>
public static class ISqlExpressionExtensions
{
    /// <summary>
    /// Provides the alias of a column or an expression
    /// </summary>
    /// <param name="expression">The column or expression</param>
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

    /// <summary>
    /// Provides the .NET type of a column or an expression
    /// </summary>
    /// <param name="expression">The column or expression</param>
    extension(ISqlExpression expression)
    {
        /// <summary>
        /// Creates the expression with a .NET type (e.g. <c>SqlExpression.Sum(o.Total).As&lt;decimal&gt;().GreaterThan(1000m)</c>, or <c>o.UserId.As&lt;long&gt;()</c>
        /// to compare a column with one of another type): it is written as the expression, and its conditions accept only values of the type, written as they are;
        /// on a typed column of the same type the conversion of the column is kept (another type, e.g. <c>As&lt;Status?&gt;()</c> on a <c>Status</c> column, writes the values as they are).
        /// The expression itself does not change; an alias given before is left out, since it belongs to the columns of a SELECT.
        /// </summary>
        /// <typeparam name="T">The .NET type of the values</typeparam>
        /// <returns>A new typed expression</returns>
        public TypedExpression<T> As<T>() => expression is ITypedExpression<T> typed ? new(typed, typed.GetDbValue) : new(expression is AliasedExpression aliased ? aliased.Expression : expression);
    }
}
