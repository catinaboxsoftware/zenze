using System;
using Xunit;
using Zenze.Scaffolding.Schema;
using Zenze.Scaffolding.Sqlite;

namespace Zenze.Tests;

/// <summary>
/// Protects the .NET types given to the types declared on SQLite columns: the known names, the affinity rules for the others and the GUID policy.
/// </summary>
public sealed class SqliteTypesTests
{
    /// <summary>
    /// Checks that the known names map as MySQL would read them, the other names by affinity, and the GUIDs follow the policy.
    /// </summary>
    [Fact]
    public void MapsTheDeclaredTypes()
    {
        Assert.Equal(typeof(long), SqliteTypes.GetClrType("INTEGER", GuidPolicy.Manual, false));
        Assert.Equal(typeof(int), SqliteTypes.GetClrType("int", GuidPolicy.Manual, false));
        Assert.Equal(typeof(uint), SqliteTypes.GetClrType("INT UNSIGNED", GuidPolicy.Manual, false));
        Assert.Equal(typeof(ulong), SqliteTypes.GetClrType("BIGINT(20) UNSIGNED", GuidPolicy.Manual, false));
        Assert.Equal(typeof(bool), SqliteTypes.GetClrType("tinyint(1)", GuidPolicy.Manual, false));
        Assert.Equal(typeof(bool), SqliteTypes.GetClrType("BOOLEAN", GuidPolicy.Manual, false));
        Assert.Equal(typeof(decimal), SqliteTypes.GetClrType("DECIMAL (10, 2)", GuidPolicy.Manual, false));
        Assert.Equal(typeof(double), SqliteTypes.GetClrType("double precision", GuidPolicy.Manual, false));
        Assert.Equal(typeof(DateTime), SqliteTypes.GetClrType("DATETIME", GuidPolicy.Manual, false));
        Assert.Equal(typeof(DateOnly), SqliteTypes.GetClrType("DATE", GuidPolicy.Manual, false));
        Assert.Equal(typeof(TimeOnly), SqliteTypes.GetClrType("TIME", GuidPolicy.Manual, false));
        Assert.Equal(typeof(string), SqliteTypes.GetClrType("VARCHAR(50)", GuidPolicy.Manual, false));
        Assert.Equal(typeof(byte[]), SqliteTypes.GetClrType("BLOB", GuidPolicy.Manual, false));

        //i nomi sconosciuti seguono le regole di affinità di SQLite
        Assert.Equal(typeof(long), SqliteTypes.GetClrType("UNSIGNED BIG INT", GuidPolicy.Manual, false));
        Assert.Equal(typeof(string), SqliteTypes.GetClrType("NATIVE CHARACTER(70)", GuidPolicy.Manual, false));
        Assert.Equal(typeof(double), SqliteTypes.GetClrType("FLOATING", GuidPolicy.Manual, false));
        Assert.Equal(typeof(decimal), SqliteTypes.GetClrType("MONEYISH", GuidPolicy.Manual, false));
        Assert.Throws<NotSupportedException>(() => SqliteTypes.GetClrType("", GuidPolicy.Manual, false));

        //i GUID, sempre testo: i tipi GUID sempre (salvo never), char(36) con auto o se indicato, mai BLOB(16)
        Assert.Equal(typeof(Guid), SqliteTypes.GetClrType("UUID", GuidPolicy.Manual, false));
        Assert.Equal(typeof(string), SqliteTypes.GetClrType("UUID", GuidPolicy.Never, false));
        Assert.Equal(typeof(string), SqliteTypes.GetClrType("CHAR(36)", GuidPolicy.Manual, false));
        Assert.Equal(typeof(Guid), SqliteTypes.GetClrType("CHAR(36)", GuidPolicy.Manual, true));
        Assert.Equal(typeof(Guid), SqliteTypes.GetClrType("char (36)", GuidPolicy.Auto, false));
        Assert.Equal(typeof(byte[]), SqliteTypes.GetClrType("BLOB(16)", GuidPolicy.Auto, false));
        Assert.Throws<NotSupportedException>(() => SqliteTypes.GetClrType("TEXT", GuidPolicy.Manual, true));
        Assert.Throws<NotSupportedException>(() => SqliteTypes.GetClrType("BINARY(16)", GuidPolicy.Manual, true));
    }

    /// <summary>
    /// Checks that the unsigned TINYINT maps to byte, and JSON to text.
    /// </summary>
    [Fact]
    public void MapsTinyIntegersAndJson()
    {
        Assert.Equal(typeof(byte), SqliteTypes.GetClrType("TINYINT UNSIGNED", GuidPolicy.Manual, false));
        Assert.Equal(typeof(sbyte), SqliteTypes.GetClrType("TINYINT", GuidPolicy.Manual, false));
        Assert.Equal(typeof(string), SqliteTypes.GetClrType("JSON", GuidPolicy.Manual, false));
    }
}
