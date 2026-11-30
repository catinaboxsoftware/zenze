using System;
using System.Data.Common;

namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Writes .NET types in the generated C# code
/// </summary>
public static class CSharpTypes
{
    /// <summary>
    /// Gets the C# name of a type: the keyword for the built-in types (e.g. <c>int</c>, <c>byte[]</c>), the simple name for the other types of System (e.g. <c>DateTime</c>), the full name for the rest (e.g. <c>System.Net.IPAddress</c>), with <c>[]</c> for arrays
    /// </summary>
    /// <param name="type">The type</param>
    /// <returns>The name</returns>
    public static string GetName(Type type) => type switch
    {
        _ when type == typeof(bool) => "bool",
        _ when type == typeof(byte) => "byte",
        _ when type == typeof(sbyte) => "sbyte",
        _ when type == typeof(short) => "short",
        _ when type == typeof(ushort) => "ushort",
        _ when type == typeof(int) => "int",
        _ when type == typeof(uint) => "uint",
        _ when type == typeof(long) => "long",
        _ when type == typeof(ulong) => "ulong",
        _ when type == typeof(float) => "float",
        _ when type == typeof(double) => "double",
        _ when type == typeof(decimal) => "decimal",
        _ when type == typeof(string) => "string",
        _ when type == typeof(byte[]) => "byte[]",
        { IsArray: true } => GetName(type.GetElementType() ?? typeof(object)) + "[]",
        { Namespace: "System" } => type.Name,
        _ => type.FullName ?? type.Name
    };

    /// <summary>
    /// Gets the method of <see cref="DbDataReader"/> that reads a value of a type: the typed getter when there is one (e.g. <c>GetInt32</c>),
    /// otherwise <c>GetFieldValue</c> with the type (e.g. <c>GetFieldValue&lt;uint&gt;</c>)
    /// </summary>
    /// <param name="type">The type of the value</param>
    /// <returns>The method name, with its type argument when needed</returns>
    public static string GetReaderMethod(Type type) => type switch
    {
        _ when type == typeof(bool) => "GetBoolean",
        _ when type == typeof(byte) => "GetByte",
        _ when type == typeof(short) => "GetInt16",
        _ when type == typeof(int) => "GetInt32",
        _ when type == typeof(long) => "GetInt64",
        _ when type == typeof(float) => "GetFloat",
        _ when type == typeof(double) => "GetDouble",
        _ when type == typeof(decimal) => "GetDecimal",
        _ when type == typeof(string) => "GetString",
        _ when type == typeof(DateTime) => "GetDateTime",
        _ when type == typeof(Guid) => "GetGuid",
        _ => $"GetFieldValue<{GetName(type)}>"
    };
}
