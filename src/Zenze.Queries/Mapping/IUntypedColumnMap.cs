using Zenze.Queries.Expressions;

namespace Zenze.Queries.Mapping;

/// <summary>
/// A mapped column without a .NET type of its values (e.g. <see cref="ColumnMap"/> or a column of a map written by hand): it takes values of any type,
/// checked by the database, where the typed columns of the generated maps (<see cref="ColumnMap{T}"/>) take only values of their type
/// </summary>
public interface IUntypedColumnMap : IColumnMap, IUntypedExpression;
