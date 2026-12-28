using System;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents an expression given a .NET type with <c>As&lt;T&gt;()</c> (e.g. <c>SqlExpression.Sum(o.Total).As&lt;decimal&gt;()</c>): it is written as the expression,
/// and its conditions accept only values of the type, written as they are, or with the conversion of a typed column of the same type
/// </summary>
/// <typeparam name="T">The .NET type of the values</typeparam>
/// <param name="expression">The expression</param>
/// <param name="toDbValue">Converts a value as the database stores it, kept from a typed column of the same type, or null to write the values as they are</param>
public sealed class TypedExpression<T>(ISqlExpression expression, Func<T, object?>? toDbValue = null) : ITypedExpression<T>
{
    /// <summary>
    /// Gets the expression
    /// </summary>
    public ISqlExpression Expression { get; } = expression;

    /// <inheritdoc />
    public object? GetDbValue(T value) => toDbValue != null ? toDbValue(value) : value;

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx) => Expression.AppendQueryStub(ctx);
}
