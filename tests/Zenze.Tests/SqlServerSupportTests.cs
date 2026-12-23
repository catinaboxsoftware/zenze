using System;
using Xunit;
using Zenze.Cli;
using Zenze.Migrations.SqlServer;
using Zenze.Scaffolding.SqlServer;

namespace Zenze.Tests;

/// <summary>
/// Protects the parts of SQL Server that need no database: the division of a script on GO, the types of the columns and the arguments of the command line
/// </summary>
public sealed class SqlServerSupportTests
{
    /// <summary>
    /// Checks that a script is divided on the lines with only GO, in any case, with a count and a comment, and not on a GO inside a text, a name or a comment, also nested
    /// </summary>
    [Fact]
    public void DividesTheScriptsOnGo()
    {
        Assert.Equal(new[] { "SELECT 1", "SELECT 2", "SELECT 2", "SELECT 3" }, SqlServerScript.GetBatches("SELECT 1\r\nGO\r\n\r\ngo\nSELECT 2\n  Go 2 -- twice\nSELECT 3\nGO;"));
        foreach (string whole in new[] { "SELECT 'a\nGO\nb'", "SELECT 'it''s\nGO\n'", "SELECT 1 AS [a\nGO\nb]", "/* a /* b */\nGO\n*/ SELECT 1", "SELECT 1 GO", "SELECT 1\nGOTO label" })
        {
            Assert.Equal(whole, Assert.Single(SqlServerScript.GetBatches(whole)));
        }
        Assert.Equal(2, SqlServerScript.GetBatches("SELECT 1 -- it's open\nGO\nSELECT 2").Count);
        Assert.Empty(SqlServerScript.GetBatches("\nGO\n"));
    }

    /// <summary>
    /// Checks that the columns map to their .NET types, the ones without a .NET type are refused, and only the older texts and dates need a type for their parameters
    /// </summary>
    [Fact]
    public void MapsTypes()
    {
        (string Name, Type Type)[] types = [("bit", typeof(bool)), ("tinyint", typeof(byte)), ("smallint", typeof(short)), ("int", typeof(int)), ("bigint", typeof(long)), ("real", typeof(float)), ("float", typeof(double)), ("money", typeof(decimal)), ("nvarchar", typeof(string)), ("uniqueidentifier", typeof(Guid)), ("date", typeof(DateOnly)), ("time", typeof(TimeOnly)), ("datetime", typeof(DateTime)), ("datetimeoffset", typeof(DateTimeOffset)), ("timestamp", typeof(byte[]))];
        Assert.All(types, item => Assert.Equal(item.Type, SqlServerTypes.GetClrType(item.Name, item.Name, false)));
        Assert.Throws<NotSupportedException>(() => SqlServerTypes.GetClrType("geography", "geography", false));
        Assert.Throws<NotSupportedException>(() => SqlServerTypes.GetClrType("char", "char(36)", true));
        Assert.Equal(("varchar", "varchar", "datetime", null), (SqlServerTypes.GetParameterType("char"), SqlServerTypes.GetParameterType("varchar"), SqlServerTypes.GetParameterType("smalldatetime"), SqlServerTypes.GetParameterType("nvarchar")));
        Assert.Equal(new[] { "nvarchar(50)", "varchar(max)", "decimal(10, 2)", "datetime2(3)", "rowversion", "int" }, new[] { SqlServerTypes.GetFullType("nvarchar", 100, 0, 0), SqlServerTypes.GetFullType("varchar", -1, 0, 0), SqlServerTypes.GetFullType("decimal", 9, 10, 2), SqlServerTypes.GetFullType("datetime2", 7, 23, 3), SqlServerTypes.GetFullType("timestamp", 8, 0, 0), SqlServerTypes.GetFullType("int", 4, 10, 0) });
    }

    /// <summary>
    /// Checks that both commands accept SQL Server by its two names, and the scaffold refuses to read its GUIDs as text
    /// </summary>
    [Fact]
    public void CommandsAcceptSqlServer()
    {
        Assert.Equal("sqlserver", MigrateArguments.Parse(["migrate", "--provider", "mssql", "--directory", "d"], "Server=x").Provider);
        Assert.Equal("sqlserver", ScaffoldArguments.Parse(["scaffold", "--provider", "SqlServer", "--output", "o", "--namespace", "N"], "Server=x").Provider);
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "sqlserver", "--output", "o", "--namespace", "N", "--guid-policy", "never"], "Server=x"));
    }
}
