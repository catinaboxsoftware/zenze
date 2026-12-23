using System;
using System.Net.NetworkInformation;
using Xunit;
using Zenze.Scaffolding.PostgreSql;

namespace Zenze.Tests;

/// <summary>
/// Protects the mapping of the PostgreSQL types that is not obvious from the type name: arrays, enumerations and opt-in GUIDs.
/// </summary>
public sealed class PostgreSqlTypesTests
{
    /// <summary>
    /// Checks that arrays map to arrays of the element type, enumerations to strings, uuid always to Guid, and the GUID option is refused on other types.
    /// </summary>
    [Fact]
    public void MapsTypes()
    {
        Assert.Equal(typeof(int[]), PostgreSqlTypes.GetClrType("int4", false, true, "integer[]", false));
        Assert.Equal(typeof(string), PostgreSqlTypes.GetClrType("status", true, false, "status", false));
        Assert.Equal(typeof(Guid), PostgreSqlTypes.GetClrType("uuid", false, false, "uuid", false));
        Assert.Throws<NotSupportedException>(() => PostgreSqlTypes.GetClrType("bpchar", false, false, "character(36)", true));
        Assert.Equal(typeof(DateTime), PostgreSqlTypes.GetClrType("timestamptz", false, false, "timestamp with time zone", false));
        Assert.Throws<NotSupportedException>(() => PostgreSqlTypes.GetClrType("text", false, false, "text", true));
        Assert.Throws<NotSupportedException>(() => PostgreSqlTypes.GetClrType("point", false, false, "point", false));
    }

    /// <summary>
    /// Checks that the values are cast for the types that refuse a text parameter or compare it as text, not for the others.
    /// </summary>
    [Fact]
    public void CastsOnlyTheTypesThatNeedIt()
    {
        Assert.All(new[] { "json", "jsonb", "xml", "citext", "bpchar" }, typeName => Assert.True(PostgreSqlTypes.IsCastNeeded(typeName, false)));
        Assert.True(PostgreSqlTypes.IsCastNeeded("status", true));
        Assert.All(new[] { "text", "varchar", "name", "int4", "uuid" }, typeName => Assert.False(PostgreSqlTypes.IsCastNeeded(typeName, false)));
    }

    /// <summary>
    /// Checks that every scalar type of PostgreSQL maps to its .NET type.
    /// </summary>
    [Fact]
    public void MapsEveryScalarType()
    {
        (string pgType, Type clrType)[] types =
        [
            ("bool", typeof(bool)), ("float4", typeof(float)), ("float8", typeof(double)), ("macaddr", typeof(PhysicalAddress)), ("macaddr8", typeof(PhysicalAddress)),
            ("date", typeof(DateOnly)), ("interval", typeof(TimeSpan)), ("bytea", typeof(byte[]))
        ];
        foreach ((string pgType, Type clrType) in types)
        {
            Assert.Equal(clrType, PostgreSqlTypes.GetClrType(pgType, false, false, pgType, false));
        }
    }
}
