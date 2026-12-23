namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents a predicate that is linked with a logical operator, allowing it to be combined with other predicates in a query
/// </summary>
/// <param name="predicate">The predicate</param>
/// <param name="logicalOperator">The logical operator combining the predicate with the previous one</param>
internal class LinkedPredicate(IPredicate predicate, LogicalOperator logicalOperator = LogicalOperator.And)
{
    /// <summary>
    /// Gets or sets the logical operator that combines this predicate with the previous one in the collection, if any
    /// </summary>
    public LogicalOperator LogicalOperator { get; set; } = logicalOperator;

    /// <summary>
    /// Gets or sets the predicate that is linked to this logical operator. It can be any <see cref="IPredicate"/>, such as a <see cref="Predicate"/>, a <see cref="PredicateCollection"/> or a custom predicate
    /// </summary>
    public IPredicate Predicate { get; set; } = predicate;
}