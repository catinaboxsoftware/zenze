using System;
using System.Linq;
using Xunit;
using Zenze.Scaffolding.MySql;
using Zenze.Scaffolding.Schema;

namespace Zenze.Tests;

/// <summary>
/// Protects the mapping of the MySQL types that is not obvious from the type name: booleans, unsigned integers, opt-in GUIDs and ENUM values with quotes.
/// </summary>
public sealed class MySqlTypesTests
{
    /// <summary>
    /// Checks that tinyint(1) and bit(1) are booleans, unsigned integers keep their sign, with the manual GUID policy a char(36) or binary(16) column is a GUID only when listed.
    /// </summary>
    [Fact]
    public void MapsTypesThatDependOnTheFullType()
    {
        Assert.Equal(typeof(bool), MySqlTypes.GetClrType("tinyint", "tinyint(1)", GuidPolicy.Manual, false));
        Assert.Equal(typeof(sbyte), MySqlTypes.GetClrType("tinyint", "tinyint", GuidPolicy.Manual, false));
        Assert.Equal(typeof(bool), MySqlTypes.GetClrType("bit", "bit(1)", GuidPolicy.Manual, false));
        Assert.Equal(typeof(uint), MySqlTypes.GetClrType("int", "int unsigned", GuidPolicy.Manual, false));
        Assert.Equal(typeof(string), MySqlTypes.GetClrType("char", "char(36)", GuidPolicy.Manual, false));
        Assert.Equal(typeof(Guid), MySqlTypes.GetClrType("binary", "binary(16)", GuidPolicy.Manual, true));
        Assert.Equal(typeof(Guid), MySqlTypes.GetClrType("uuid", "uuid", GuidPolicy.Manual, false));
        Assert.Throws<NotSupportedException>(() => MySqlTypes.GetClrType("varchar", "varchar(36)", GuidPolicy.Manual, true));
        Assert.Throws<NotSupportedException>(() => MySqlTypes.GetClrType("geometry", "geometry", GuidPolicy.Manual, false));
    }

    /// <summary>
    /// Checks that the GUID policy reads as Guid every column that can hold one (auto), the uuid columns plus the listed ones (manual), or none (never: uuid and char(36) as text, binary(16) as bytes).
    /// </summary>
    [Fact]
    public void FollowsTheGuidPolicy()
    {
        Assert.Equal(new[] { typeof(Guid), typeof(Guid), typeof(Guid) }, new[] { ("char", "char(36)"), ("binary", "binary(16)"), ("uuid", "uuid") }.Select(type => MySqlTypes.GetClrType(type.Item1, type.Item2, GuidPolicy.Auto, false)));
        Assert.Equal(new[] { typeof(string), typeof(byte[]), typeof(Guid), typeof(Guid) }, new[] { ("char", "char(36)", false), ("binary", "binary(16)", false), ("uuid", "uuid", false), ("char", "char(36)", true) }.Select(type => MySqlTypes.GetClrType(type.Item1, type.Item2, GuidPolicy.Manual, type.Item3)));
        Assert.Equal(new[] { typeof(string), typeof(byte[]), typeof(string) }, new[] { ("char", "char(36)"), ("binary", "binary(16)"), ("uuid", "uuid") }.Select(type => MySqlTypes.GetClrType(type.Item1, type.Item2, GuidPolicy.Never, false)));
        Assert.Equal(typeof(string), MySqlTypes.GetClrType("char", "char(10)", GuidPolicy.Auto, false));
    }

    /// <summary>
    /// Checks that ENUM values are read in order, decoding doubled quotes and backslash escapes, keeping commas and parentheses inside values.
    /// </summary>
    [Fact]
    public void ReadsEnumValues()
    {
        Assert.Equal(new[] { "new", "it's", "a,b", "", "a\\b", "x\ny", "(p)" }, MySqlTypes.GetEnumValues("enum('new','it''s','a,b','','a\\\\b','x\\ny','(p)')"));
        Assert.Empty(MySqlTypes.GetEnumValues("varchar(10)"));
    }

    /// <summary>
    /// Checks that the numeric, time and year types map to their .NET types, signed or unsigned, and the ENUM escapes for return, NUL and Ctrl-Z are decoded.
    /// </summary>
    [Fact]
    public void MapsTheRemainingTypesAndDecodesEveryEscape()
    {
        Assert.Equal(typeof(ulong), MySqlTypes.GetClrType("bigint", "bigint unsigned", GuidPolicy.Manual, false));
        Assert.Equal(typeof(float), MySqlTypes.GetClrType("float", "float", GuidPolicy.Manual, false));
        Assert.Equal(typeof(double), MySqlTypes.GetClrType("double", "double", GuidPolicy.Manual, false));
        Assert.Equal(typeof(double), MySqlTypes.GetClrType("real", "real", GuidPolicy.Manual, false));
        Assert.Equal(typeof(TimeSpan), MySqlTypes.GetClrType("time", "time", GuidPolicy.Manual, false));
        Assert.Equal(typeof(short), MySqlTypes.GetClrType("year", "year", GuidPolicy.Manual, false));
        Assert.Equal(new[] { "a\rb", "a\0b", "a\u001Ab" }, MySqlTypes.GetEnumValues("enum('a\\rb','a\\0b','a\\Zb')"));
    }
}
