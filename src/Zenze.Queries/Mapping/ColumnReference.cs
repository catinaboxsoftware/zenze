namespace Zenze.Queries.Mapping;

/// <summary>
/// Represents a column given by name or by map, whose name is read only when the query is built, as every name of a mapped table or column
/// </summary>
internal sealed class ColumnReference
{
    /// <summary>
    /// Holds the column name, when given by name
    /// </summary>
    private readonly string? _name;

    /// <summary>
    /// Holds the mapped column, when given by map
    /// </summary>
    private readonly ColumnMapBase? _column;

    /// <summary>
    /// Creates the reference of a column given by name
    /// </summary>
    /// <param name="name">The column name</param>
    public ColumnReference(string name) => _name = name;

    /// <summary>
    /// Creates the reference of a mapped column
    /// </summary>
    /// <param name="column">The mapped column</param>
    public ColumnReference(ColumnMapBase column) => _column = column;

    /// <summary>
    /// Gets the column name, without table: the name given or the name of the mapped column
    /// </summary>
    /// <returns>The column name</returns>
    public string GetName() => _column?.Name ?? _name ?? string.Empty;
}
