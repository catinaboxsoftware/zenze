using System.Collections.Generic;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;

namespace Zenze.Queries.Statements;

/// <summary>
/// Represents the parts of an INSERT already checked, given to the dialects that write it in a form of their own (see <c>SqlDialectBase.AppendInsert</c>)
/// </summary>
/// <param name="TableName">The table the rows are inserted into, optionally qualified with the schema</param>
/// <param name="Table">The map of the table, or null when it is given by name</param>
/// <param name="Columns">The inserted columns, at least one</param>
/// <param name="Rows">The values of each row, in the order of the columns; empty when the rows come from a query</param>
/// <param name="Source">The query returning the rows (INSERT ... SELECT), or null for a list of values</param>
/// <param name="Conflict">The handling of unique key conflicts, or null when there is none (also with <see cref="IgnoreModifier"/>, which is among the modifiers)</param>
/// <param name="ReturningColumns">The columns of the inserted rows the query returns, empty for none</param>
/// <param name="Modifiers">The modifiers of the statement, empty for none; the dialect must write or refuse each of them</param>
/// <param name="Hints">The optimizer hints, empty for none; the dialect must write or refuse them</param>
public sealed record InsertStatement(string TableName, TableMapBase? Table, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<ISqlExpression>> Rows, IQuery? Source, InsertConflict? Conflict, IReadOnlyList<string> ReturningColumns, IReadOnlyList<IQueryModifier> Modifiers, IReadOnlyList<OptimizerHint> Hints);
