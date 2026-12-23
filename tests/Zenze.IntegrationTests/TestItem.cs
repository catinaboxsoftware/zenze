using System.Data.Common;

namespace Zenze.IntegrationTests;

/// <summary>
/// Represents a row of the test table used by the session tests, shaped like a generated entity
/// </summary>
public sealed class TestItem
{
    /// <summary>
    /// Gets or sets the identifier
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Gets or sets the name, or null
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Reads the current row of a reader, finding the columns by name
    /// </summary>
    /// <param name="reader">The reader, positioned on the row</param>
    /// <returns>The item</returns>
    public static TestItem Read(DbDataReader reader)
    {
        int name = reader.GetOrdinal("name");
        return new TestItem { Id = reader.GetInt32(reader.GetOrdinal("id")), Name = reader.IsDBNull(name) ? null : reader.GetString(name) };
    }
}
