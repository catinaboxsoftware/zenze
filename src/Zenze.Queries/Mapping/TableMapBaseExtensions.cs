namespace Zenze.Queries.Mapping;

/// <summary>
/// Provides the names a table map is written with
/// </summary>
public static class TableMapBaseExtensions
{
    /// <summary>
    /// Provides the names a table map is written with
    /// </summary>
    /// <param name="table">The table map</param>
    extension(TableMapBase table)
    {
        /// <summary>
        /// Gets the table name qualified with its schema, when it has one (e.g. "shop.orders"), otherwise the table name
        /// </summary>
        public string QualifiedName => table.GetSchema() == null ? table.GetName() : $"{table.GetSchema()}.{table.GetName()}";

        /// <summary>
        /// Gets the name that references the table in the rest of the query: its alias, or the qualified name when it has none
        /// </summary>
        public string ReferenceName => table.GetAlias() ?? table.QualifiedName;
    }
}
