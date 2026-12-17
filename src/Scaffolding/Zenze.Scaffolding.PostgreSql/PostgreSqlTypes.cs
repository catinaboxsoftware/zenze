using System;
using System.Net;
using System.Net.NetworkInformation;

namespace Zenze.Scaffolding.PostgreSql;

/// <summary>
/// Maps the PostgreSQL column types to .NET types
/// </summary>
public static class PostgreSqlTypes
{
    /// <summary>
    /// Gets the .NET type of the values of a column, without nullability: integers and floating point numbers by size, <c>numeric</c> and <c>money</c> are <see cref="decimal"/>,
    /// text, JSON, XML and enumerations are <see cref="string"/>, <c>inet</c> is <see cref="IPAddress"/>, <c>macaddr</c> is <see cref="PhysicalAddress"/>,
    /// <c>uuid</c> is <see cref="Guid"/>, <c>date</c> is <see cref="DateOnly"/>,
    /// <c>timestamp</c> and <c>timestamptz</c> are <see cref="DateTime"/>, <c>time</c> is <see cref="TimeOnly"/>, <c>interval</c> is <see cref="TimeSpan"/>,
    /// <c>bytea</c> is a byte array, and an array of one of these types is an array of its .NET type.
    /// Only <c>uuid</c> holds GUIDs: Npgsql cannot read a <c>character(36)</c> column as <see cref="Guid"/>, nor compare it with a GUID parameter.
    /// Npgsql reads <c>timestamptz</c> as a UTC <see cref="DateTime"/> and requires UTC values to write it, while <c>timestamp</c> takes local or unspecified ones;
    /// an <c>interval</c> with months or years, an infinite timestamp, or a <c>numeric</c> beyond the range of <see cref="decimal"/> cannot be read into these types.
    /// </summary>
    /// <param name="typeName">The name of the type in pg_type (e.g. <c>int4</c>, <c>varchar</c>), or of its element type for an array</param>
    /// <param name="isEnum">Whether the type is an enumeration (CREATE TYPE ... AS ENUM)</param>
    /// <param name="isArray">Whether the column is an array of the type</param>
    /// <param name="fullType">The full type (e.g. <c>character(36)</c>), as written by format_type</param>
    /// <param name="isGuid">Whether the column holds GUIDs</param>
    /// <returns>The .NET type</returns>
    /// <exception cref="NotSupportedException">Thrown when the type has no .NET mapping, or a GUID is asked on a type other than <c>uuid</c></exception>
    public static Type GetClrType(string typeName, bool isEnum, bool isArray, string fullType, bool isGuid)
    {
        if (isGuid) return !isArray && typeName == "uuid" ? typeof(Guid) : throw new NotSupportedException($"A GUID column must be uuid, not {fullType}: Npgsql cannot read nor compare other types as Guid");
        Type type = isEnum ? typeof(string) : typeName switch
        {
            "bool" => typeof(bool),
            "int2" => typeof(short),
            "int4" => typeof(int),
            "int8" => typeof(long),
            "float4" => typeof(float),
            "float8" => typeof(double),
            "numeric" or "money" => typeof(decimal),
            "varchar" or "bpchar" or "text" or "citext" or "name" or "json" or "jsonb" or "xml" => typeof(string),
            "inet" => typeof(IPAddress),
            "macaddr" or "macaddr8" => typeof(PhysicalAddress),
            "uuid" => typeof(Guid),
            "date" => typeof(DateOnly),
            "timestamp" or "timestamptz" => typeof(DateTime),
            "time" => typeof(TimeOnly),
            "interval" => typeof(TimeSpan),
            "bytea" => typeof(byte[]),
            _ => throw new NotSupportedException($"The PostgreSQL type {fullType} has no .NET mapping")
        };
        return isArray ? type.MakeArrayType() : type;
    }

    /// <summary>
    /// Gets whether the values of a column of a type must be cast: PostgreSQL does not convert a text parameter to enumerations, json, jsonb and xml (the network types are written with their own .NET types),
    /// and compares citext and character columns with a text parameter as text, so that citext would not ignore the case and neither would use its index
    /// </summary>
    /// <param name="typeName">The name of the type in pg_type, or of its element type for an array, or of its base type for a domain</param>
    /// <param name="isEnum">Whether the type is an enumeration</param>
    /// <returns>True if the values must be cast</returns>
    public static bool IsCastNeeded(string typeName, bool isEnum) => isEnum || typeName is "json" or "jsonb" or "xml" or "citext" or "bpchar";
}
