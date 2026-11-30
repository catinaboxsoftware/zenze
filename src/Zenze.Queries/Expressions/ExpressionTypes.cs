namespace Zenze.Queries.Expressions;

/// <summary>
/// Gives a column or an expression a .NET type, so that its conditions accept only values of that type
/// </summary>
public static class ExpressionTypes
{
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
