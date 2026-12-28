namespace Zenze.Queries.Modifiers;

/// <summary>
/// Asks a query for a variant of its statement that databases write in their own way, such as skipping the rows the database would refuse (<see cref="IgnoreModifier"/>).
/// The modifier holds no syntax: the dialect writes it when the query is built, right after the statement keyword and its hints, or refuses it with <see cref="System.NotSupportedException"/>
/// when the database has no such variant of that statement. The provider packages define the modifiers that only their databases have.
/// </summary>
public interface IQueryModifier
{
}
