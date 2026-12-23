namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents an expression with the .NET type of its values (e.g. a column of a generated map, or an expression typed with <c>As&lt;T&gt;()</c>):
/// the conditions on it accept only values of that type, so a value of another type is a compile error, and convert them as the database stores them
/// </summary>
/// <typeparam name="T">The .NET type of the values</typeparam>
public interface ITypedExpression<T> : ISqlExpression
{
    /// <summary>
    /// Gets the value written to the database for a value of the expression (e.g. the text of an enumeration, a GUID as text, a cast to a PostgreSQL type)
    /// </summary>
    /// <param name="value">The value</param>
    /// <returns>The value to write as a parameter, or an expression written as it is</returns>
    object? GetDbValue(T value);
}
