using System;

namespace Zenze.Scaffolding.SqlServer;

/// <summary>
/// Maps the SQL Server column types to .NET types
/// </summary>
public static class SqlServerTypes
{
    /// <summary>
    /// Gets the .NET type of the values of a column, without nullability: integers and floating point numbers by size, <c>decimal</c>, <c>numeric</c>, <c>money</c> and <c>smallmoney</c> are <see cref="decimal"/>,
    /// texts, <c>xml</c> and <c>json</c> are <see cref="string"/>, <c>uniqueidentifier</c> is <see cref="Guid"/>, <c>date</c> is <see cref="DateOnly"/>, <c>time</c> is <see cref="TimeOnly"/>,
    /// <c>datetime</c>, <c>datetime2</c> and <c>smalldatetime</c> are <see cref="DateTime"/>, <c>datetimeoffset</c> is <see cref="DateTimeOffset"/>, binary types and <c>rowversion</c> are byte arrays.
    /// The types that need their own .NET library (<c>geography</c>, <c>geometry</c>, <c>hierarchyid</c>) and <c>sql_variant</c> are refused
    /// </summary>
    /// <param name="typeName">The name of the system type (e.g. <c>nvarchar</c>), also for a column of an alias type</param>
    /// <param name="fullType">The full type (e.g. <c>nvarchar(50)</c>), for the error message</param>
    /// <param name="isGuid">Whether the column was asked as GUID</param>
    /// <returns>The .NET type</returns>
    /// <exception cref="NotSupportedException">Thrown when the type has no .NET mapping, or a GUID is asked on a type other than <c>uniqueidentifier</c></exception>
    public static Type GetClrType(string typeName, string fullType, bool isGuid)
    {
        if (isGuid && typeName != "uniqueidentifier")
        {
            throw new NotSupportedException($"A GUID column must be uniqueidentifier, not {fullType}: Microsoft.Data.SqlClient cannot read nor compare other types as Guid");
        }
        return typeName switch
        {
            "bit" => typeof(bool),
            "tinyint" => typeof(byte),
            "smallint" => typeof(short),
            "int" => typeof(int),
            "bigint" => typeof(long),
            "real" => typeof(float),
            "float" => typeof(double),
            "decimal" or "numeric" or "money" or "smallmoney" => typeof(decimal),
            "char" or "varchar" or "text" or "nchar" or "nvarchar" or "ntext" or "xml" or "json" => typeof(string),
            "uniqueidentifier" => typeof(Guid),
            "date" => typeof(DateOnly),
            "time" => typeof(TimeOnly),
            "datetime" or "datetime2" or "smalldatetime" => typeof(DateTime),
            "datetimeoffset" => typeof(DateTimeOffset),
            "binary" or "varbinary" or "image" or "timestamp" => typeof(byte[]),
            _ => throw new NotSupportedException($"The SQL Server type {fullType} has no .NET mapping")
        };
    }

    /// <summary>
    /// Gets the type to give the parameters of a column when the one deduced from the .NET value would make SQL Server convert the column, and so not use its index or compare a different value:
    /// <c>varchar</c> for the texts that are not Unicode and <c>datetime</c> for the older dates
    /// </summary>
    /// <param name="typeName">The name of the system type</param>
    /// <returns>The type of the parameters, or null for the one deduced from the value</returns>
    public static string? GetParameterType(string typeName) => typeName switch
    {
        "char" or "varchar" or "text" => "varchar",
        "datetime" or "smalldatetime" => "datetime",
        _ => null
    };

    /// <summary>
    /// Gets the full type of a column as it is declared
    /// </summary>
    /// <param name="typeName">The name of the system type</param>
    /// <param name="maxLength">The length in bytes, -1 for max</param>
    /// <param name="precision">The precision</param>
    /// <param name="scale">The scale</param>
    /// <returns>The full type (e.g. <c>nvarchar(50)</c>, <c>decimal(10, 2)</c>)</returns>
    public static string GetFullType(string typeName, int maxLength, int precision, int scale) => typeName switch
    {
        "char" or "varchar" or "binary" or "varbinary" => $"{typeName}({(maxLength == -1 ? "max" : maxLength)})",
        "nchar" or "nvarchar" => $"{typeName}({(maxLength == -1 ? "max" : maxLength / 2)})",
        "decimal" or "numeric" => $"{typeName}({precision}, {scale})",
        "time" or "datetime2" or "datetimeoffset" => $"{typeName}({scale})",
        "timestamp" => "rowversion",
        _ => typeName
    };
}
