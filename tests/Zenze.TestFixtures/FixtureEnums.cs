using System;

namespace Zenze.TestFixtures;

/// <summary>
/// Provides sample enumerations: one enumeration for each ENUM column, with the conversions from and to the values stored in the database
/// </summary>
public static class FixtureEnums
{
    /// <summary>
    /// Represents the values of the status column
    /// </summary>
    public enum Status
    {
        /// <summary>
        /// Represents the database value <c>draft</c>
        /// </summary>
        Draft,

        /// <summary>
        /// Represents the database value <c>published</c>
        /// </summary>
        Published
    }

    /// <summary>
    /// Gets the value of the status column from the value stored in the database
    /// </summary>
    /// <param name="value">The value stored in the database</param>
    /// <returns>The value</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not one of the declared values</exception>
    public static Status GetStatus(string value) => value switch
    {
        "draft" => Status.Draft,
        "published" => Status.Published,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Not a value of the status column")
    };

    /// <summary>
    /// Gets the value stored in the database for a value of the status column
    /// </summary>
    /// <param name="value">The value</param>
    /// <returns>The value stored in the database</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not a member of the enumeration</exception>
    public static string GetDbValue(Status value) => value switch
    {
        Status.Draft => "draft",
        Status.Published => "published",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Not a value of the status column")
    };
}
