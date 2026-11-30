namespace Zenze.Queries.Mapping;

/// <summary>
/// Gives the code that works on any column of a map the untyped methods of the query builder
/// </summary>
public static class ColumnMapUntyping
{
    extension(IColumnMap column)
    {
        /// <summary>
        /// Gets the column without its .NET type (e.g. <c>Set(column.AsUntyped(), value)</c> for every column of <see cref="ITableMap.Columns"/>):
        /// the values are written as they are, so they must already be the values stored in the database, without the type check and the conversion of a typed column
        /// </summary>
        /// <returns>The untyped column; a column already without a type is returned as it is</returns>
        public IUntypedColumnMap AsUntyped() => column as IUntypedColumnMap ?? new UntypedColumnMap(column);
    }
}
