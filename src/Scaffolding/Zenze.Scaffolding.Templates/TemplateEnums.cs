using System;

namespace Zenze.Scaffolding.Templates;

/// <summary>
/// Template of the enumerations of a table: one enumeration for each ENUM column, with the conversions from and to the values stored in the database
/// </summary>
/// <template>Class name: the entity name followed by Enums; generated only for a table with ENUM columns.</template>
public static class TemplateEnums
{
    /// <summary>
    /// Values of the status column
    /// </summary>
    /// <template>One enumeration for each ENUM column, named like the entity property; one member for each value, in PascalCase, in declaration order.</template>
    public enum Status
    {
        /// <summary>
        /// Database value <c>draft</c>
        /// </summary>
        Draft,

        /// <summary>
        /// Database value <c>published</c>
        /// </summary>
        Published
    }

    /// <summary>
    /// Gets the value of the status column from the value stored in the database
    /// </summary>
    /// <param name="value">The value stored in the database</param>
    /// <returns>The value</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not one of the declared values</exception>
    /// <template>One method for each ENUM column, named Get followed by the enumeration name, with one case for each value.</template>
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
    /// <template>One overload for each ENUM column, with one case for each value.</template>
    public static string GetDbValue(Status value) => value switch
    {
        Status.Draft => "draft",
        Status.Published => "published",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Not a value of the status column")
    };
}
