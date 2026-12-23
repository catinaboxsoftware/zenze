namespace Zenze.Queries.Predicates;

/// <summary>
/// Represents a logical operator that can be used to combine predicates in a query
/// </summary>
public enum LogicalOperator
{
    /// <summary>
    /// Represents the logical AND operator, which combines two predicates and returns true if both predicates are true
    /// </summary>
    And,

    /// <summary>
    /// Represents the logical OR operator, which combines two predicates and returns true if at least one of the predicates is true
    /// </summary>
    Or,
}
