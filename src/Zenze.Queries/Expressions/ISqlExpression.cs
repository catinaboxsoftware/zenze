using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents an SQL expression (a function call, a column, a value or raw SQL) that can be used wherever an operand is expected:
/// in SELECT columns, predicates, ORDER BY and GROUP BY. Create expressions with <see cref="SqlExpression"/>.
/// </summary>
public interface ISqlExpression : IQueryStub;
