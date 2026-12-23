namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents an expression without a .NET type: a column written by name, a function, an operation, raw SQL. The conditions on it accept a value of any type,
/// which the database checks when the query runs; the typed columns of the generated maps are <see cref="ITypedExpression{T}"/> instead.
/// </summary>
public interface IUntypedExpression : ISqlExpression;
