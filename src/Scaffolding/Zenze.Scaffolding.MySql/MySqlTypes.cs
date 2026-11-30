using System;
using System.Collections.Generic;
using System.Text;

using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.MySql;

/// <summary>
/// Maps the MySQL and MariaDB column types to .NET types, and reads the values of ENUM columns
/// </summary>
public static class MySqlTypes
{
    /// <summary>
    /// Gets the .NET type of the values of a column, without nullability: <c>tinyint(1)</c> and <c>bit(1)</c> are <see cref="bool"/>,
    /// unsigned integers are unsigned types, text, ENUM, SET and JSON are <see cref="string"/>, <c>date</c> is <see cref="DateOnly"/>,
    /// <c>datetime</c> and <c>timestamp</c> are <see cref="DateTime"/>, <c>time</c> is <see cref="TimeSpan"/>, binary and BLOB are byte arrays.
    /// Which of <c>char(36)</c>, <c>binary(16)</c> and the MariaDB <c>uuid</c> type are a <see cref="Guid"/> depends on the GUID policy (see <see cref="GuidPolicy"/>).
    /// The MariaDB <c>inet4</c> and <c>inet6</c> types are <see cref="string"/>.
    /// </summary>
    /// <param name="dataType">The base type (e.g. <c>int</c>), as DATA_TYPE of information_schema.COLUMNS</param>
    /// <param name="columnType">The full type (e.g. <c>int unsigned</c>, <c>tinyint(1)</c>), as COLUMN_TYPE of information_schema.COLUMNS</param>
    /// <param name="guidPolicy">Which columns that can hold a GUID are read as <see cref="Guid"/></param>
    /// <param name="isGuidColumn">Whether the column is listed among the GUID columns, for <see cref="GuidPolicy.Manual"/></param>
    /// <returns>The .NET type</returns>
    /// <exception cref="NotSupportedException">Thrown when the type has no .NET mapping, or a listed GUID column is not <c>char(36)</c>, <c>binary(16)</c> or <c>uuid</c></exception>
    public static Type GetClrType(string dataType, string columnType, GuidPolicy guidPolicy, bool isGuidColumn)
    {
        string type = columnType.ToLowerInvariant();
        bool canBeGuid = type is "char(36)" or "binary(16)" or "uuid";
        if (isGuidColumn && !canBeGuid) throw new NotSupportedException($"A GUID column must be char(36), binary(16) or uuid, not {columnType}");

        //scelgo il GUID secondo la policy: tutto il convertibile, uuid più le colonne indicate, oppure niente (uuid come testo)
        if ((guidPolicy == GuidPolicy.Auto && canBeGuid) || (guidPolicy == GuidPolicy.Manual && (isGuidColumn || type == "uuid"))) return typeof(Guid);
        if (type == "uuid") return typeof(string);
        bool unsigned = type.Contains(" unsigned", StringComparison.Ordinal);
        return dataType.ToLowerInvariant() switch
        {
            "tinyint" when type.StartsWith("tinyint(1)", StringComparison.Ordinal) => typeof(bool),
            "tinyint" => unsigned ? typeof(byte) : typeof(sbyte),
            "smallint" => unsigned ? typeof(ushort) : typeof(short),
            "mediumint" or "int" or "integer" => unsigned ? typeof(uint) : typeof(int),
            "bigint" => unsigned ? typeof(ulong) : typeof(long),
            "bit" => type == "bit(1)" ? typeof(bool) : typeof(ulong),
            "decimal" or "numeric" => typeof(decimal),
            "float" => typeof(float),
            "double" or "real" => typeof(double),
            "char" or "varchar" or "tinytext" or "text" or "mediumtext" or "longtext" or "enum" or "set" or "json" or "inet4" or "inet6" => typeof(string),
            "date" => typeof(DateOnly),
            "datetime" or "timestamp" => typeof(DateTime),
            "time" => typeof(TimeSpan),
            "year" => typeof(short),
            "binary" or "varbinary" or "tinyblob" or "blob" or "mediumblob" or "longblob" => typeof(byte[]),
            _ => throw new NotSupportedException($"The MySQL type {columnType} has no .NET mapping")
        };
    }

    /// <summary>
    /// Gets the values of an ENUM column from its full type, decoding the doubled quotes and the backslash escapes MySQL writes there
    /// (e.g. <c>enum('new','it''s','a\\b')</c> gives <c>new</c>, <c>it's</c> and <c>a\b</c>)
    /// </summary>
    /// <param name="columnType">The full type, as COLUMN_TYPE of information_schema.COLUMNS</param>
    /// <returns>The values in declaration order, or none if the column is not an ENUM</returns>
    public static IReadOnlyList<string> GetEnumValues(string columnType)
    {
        if (!columnType.StartsWith("enum(", StringComparison.OrdinalIgnoreCase)) return [];

        //leggo i valori tra apici, dove MySQL raddoppia gli apici e scrive con una barra rovesciata le barre e i caratteri di controllo
        List<string> values = [];
        StringBuilder value = new();
        bool quoted = false;
        for (int i = "enum(".Length; i < columnType.Length; i++)
        {
            char c = columnType[i];
            if (!quoted)
            {
                quoted = c == '\'';
            }
            else if (c == '\\' && i + 1 < columnType.Length)
            {
                i++;
                value.Append(columnType[i] switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    '0' => '\0',
                    'Z' => '\u001A',
                    _ => columnType[i]
                });
            }
            else if (c != '\'')
            {
                value.Append(c);
            }
            else if (i + 1 < columnType.Length && columnType[i + 1] == '\'')
            {
                //se l'apice è raddoppiato è un apice del valore, altrimenti chiude il valore
                value.Append('\'');
                i++;
            }
            else
            {
                values.Add(value.ToString());
                value.Clear();
                quoted = false;
            }
        }
        return values;
    }
}
