using System;
using System.Data.Common;

namespace Zenze.Ado;

/// <summary>
/// Holds the names and the types of the columns of a result and the function that maps its rows
/// </summary>
/// <typeparam name="TRow">The type of the objects</typeparam>
/// <param name="names">The names of the columns, in order</param>
/// <param name="types">The types of the columns, in order</param>
/// <param name="read">The function that maps the current row</param>
internal sealed class RowMapperShape<TRow>(string[] names, Type[] types, Func<DbDataReader, TRow> read)
{
    /// <summary>
    /// Gets the function that maps the current row
    /// </summary>
    internal Func<DbDataReader, TRow> Read { get; } = read;

    /// <summary>
    /// Tells whether a reader has the columns of this shape, with the same names and types in the same order
    /// </summary>
    /// <param name="reader">The reader</param>
    /// <returns>True when the columns are the same</returns>
    internal bool IsMatch(DbDataReader reader)
    {
        if (reader.FieldCount != names.Length) return false;
        for (int ordinal = 0; ordinal < names.Length; ordinal++)
        {
            if (!string.Equals(reader.GetName(ordinal), names[ordinal], StringComparison.Ordinal) || reader.GetFieldType(ordinal) != types[ordinal]) return false;
        }
        return true;
    }
}
