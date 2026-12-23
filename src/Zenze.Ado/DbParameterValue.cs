using System.Data;

namespace Zenze.Ado;

/// <summary>
/// Represents the value of a parameter with the type to give it, for the cases where the type the driver deduces from the .NET value is not the right one
/// (e.g. on SQL Server a <see cref="string"/> sent as nvarchar to a varchar column, or a date sent as datetime, which loses precision).
/// It can be passed wherever a parameter value is accepted, and reaches the driver as it is, without the conversions of the dialect (e.g. the one of the decimals on SQLite); the type is the one of ADO.NET, common to every driver
/// </summary>
/// <param name="Value">The value, or null for NULL</param>
/// <param name="DbType">The type of the parameter</param>
public sealed record DbParameterValue(object? Value, DbType DbType)
{
    /// <summary>
    /// Gets the size of a type with a variable length, -1 for the largest one, or null to leave it to the driver
    /// </summary>
    public int? Size { get; init; }

    /// <summary>
    /// Gets the number of digits of a decimal, or null to leave it to the driver
    /// </summary>
    public byte? Precision { get; init; }

    /// <summary>
    /// Gets the number of decimal digits of a decimal, or null to leave it to the driver
    /// </summary>
    public byte? Scale { get; init; }
}
