using System;
using System.Text.RegularExpressions;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.Sqlite;

/// <summary>
/// Maps the types declared on SQLite columns to .NET types. SQLite keeps the declared type as written and stores each value with the type of the value,
/// so the .NET type follows the declared name, as MySQL would read it, and falls back to the type affinity rules of SQLite for the other names.
/// </summary>
public static partial class SqliteTypes
{
    /// <summary>
    /// Gets the .NET type of the values of a column, without nullability, from its declared type:
    /// <c>BOOLEAN</c>, <c>BOOL</c> and <c>TINYINT(1)</c> are <see cref="bool"/>; <c>TINYINT</c>, <c>SMALLINT</c>, <c>MEDIUMINT</c> and <c>INT</c> are integers by size, also <c>UNSIGNED</c>;
    /// <c>INTEGER</c> and <c>BIGINT</c> are <see cref="long"/>, the size of the SQLite integers and of the rowid;
    /// <c>REAL</c>, <c>DOUBLE</c> and <c>FLOAT</c> are <see cref="double"/>; <c>DECIMAL</c>, <c>NUMERIC</c> and <c>MONEY</c> are <see cref="decimal"/>;
    /// <c>DATE</c> is <see cref="DateOnly"/>, <c>DATETIME</c> and <c>TIMESTAMP</c> are <see cref="DateTime"/>, <c>TIME</c> is <see cref="TimeOnly"/>;
    /// <c>BLOB</c>, <c>BINARY</c> and <c>VARBINARY</c> are byte arrays; the text types and <c>JSON</c> are <see cref="string"/>.
    /// The other names follow the affinity rules of SQLite: with INT an integer (<see cref="long"/>), with CHAR, CLOB or TEXT a string,
    /// with BLOB bytes, with REAL, FLOA or DOUB a <see cref="double"/>, otherwise a <see cref="decimal"/>.
    /// The GUIDs follow <paramref name="guidPolicy"/>: <c>UUID</c>, <c>GUID</c> and <c>UNIQUEIDENTIFIER</c> always hold GUIDs, <c>CHAR(36)</c> may hold them, as uppercase text.
    /// They are text: Microsoft.Data.Sqlite writes a <see cref="Guid"/> as text, so a <c>BINARY(16)</c> or <c>BLOB(16)</c> column is always a byte array.
    /// </summary>
    /// <param name="declaredType">The type declared on the column (e.g. <c>VARCHAR(50)</c>, <c>INTEGER</c>)</param>
    /// <param name="guidPolicy">Which columns that can hold a GUID are read as <see cref="Guid"/></param>
    /// <param name="isGuidColumn">Whether the column is listed among the GUID columns</param>
    /// <returns>The .NET type</returns>
    /// <exception cref="NotSupportedException">Thrown when the column has no declared type, or a GUID is asked on a type that cannot hold one</exception>
    public static Type GetClrType(string declaredType, GuidPolicy guidPolicy, bool isGuidColumn)
    {
        string type = SpacesRegex().Replace(declaredType.Trim().ToUpperInvariant(), " ").Replace(" (", "(", StringComparison.Ordinal);
        if (type.Length == 0) throw new NotSupportedException("A column without a declared type has no .NET mapping: declare its type, or in a view give it one with CAST");
        string name = type.Split('(')[0].Trim();
        bool isGuidType = name is "UUID" or "GUID" or "UNIQUEIDENTIFIER";
        bool canBeGuid = isGuidType || type == "CHAR(36)";
        if (isGuidColumn && !canBeGuid) throw new NotSupportedException($"A GUID column must be UUID, GUID, UNIQUEIDENTIFIER or CHAR(36), not {declaredType}: Microsoft.Data.Sqlite writes GUIDs as text");

        //scelgo il GUID secondo la policy: tutto il convertibile, i tipi GUID più le colonne indicate, oppure niente (GUID come testo)
        if ((guidPolicy == GuidPolicy.Auto && canBeGuid) || (guidPolicy == GuidPolicy.Manual && (isGuidColumn || isGuidType))) return typeof(Guid);
        if (isGuidType) return typeof(string);
        bool unsigned = type.EndsWith(" UNSIGNED", StringComparison.Ordinal);
        if (unsigned) name = type[..^" UNSIGNED".Length].Split('(')[0].Trim();
        //per i tipi non elencati applico le regole di affinità di sqlite, nello stesso ordine
        return name switch
        {
            "BOOLEAN" or "BOOL" => typeof(bool),
            "TINYINT" when type.StartsWith("TINYINT(1)", StringComparison.Ordinal) => typeof(bool),
            "TINYINT" => unsigned ? typeof(byte) : typeof(sbyte),
            "SMALLINT" => unsigned ? typeof(ushort) : typeof(short),
            "MEDIUMINT" or "INT" => unsigned ? typeof(uint) : typeof(int),
            "INTEGER" or "BIGINT" => unsigned ? typeof(ulong) : typeof(long),
            "REAL" or "DOUBLE" or "DOUBLE PRECISION" or "FLOAT" => typeof(double),
            "DECIMAL" or "NUMERIC" or "MONEY" => typeof(decimal),
            "DATE" => typeof(DateOnly),
            "DATETIME" or "TIMESTAMP" => typeof(DateTime),
            "TIME" => typeof(TimeOnly),
            "BLOB" or "BINARY" or "VARBINARY" => typeof(byte[]),
            "JSON" => typeof(string),
            _ when name.Contains("INT", StringComparison.Ordinal) => typeof(long),
            _ when name.Contains("CHAR", StringComparison.Ordinal) || name.Contains("CLOB", StringComparison.Ordinal) || name.Contains("TEXT", StringComparison.Ordinal) => typeof(string),
            _ when name.Contains("BLOB", StringComparison.Ordinal) => typeof(byte[]),
            _ when name.Contains("REAL", StringComparison.Ordinal) || name.Contains("FLOA", StringComparison.Ordinal) || name.Contains("DOUB", StringComparison.Ordinal) => typeof(double),
            _ => typeof(decimal)
        };
    }

    /// <summary>
    /// Matches the runs of white space of a declared type
    /// </summary>
    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();
}
