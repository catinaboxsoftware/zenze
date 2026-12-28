using Zenze.Queries.Clauses;
using Zenze.Queries.Mapping;
using Zenze.Queries.Predicates;

namespace Zenze.Orm.Joins;

/// <summary>
/// Represents a table joined to the reads of a crudder
/// </summary>
/// <param name="Table">The joined table</param>
/// <param name="JoinType">The type of join</param>
/// <param name="On">The join condition</param>
internal sealed record RelatedTable(TableMapBase Table, JoinType JoinType, PredicateCollection On);
