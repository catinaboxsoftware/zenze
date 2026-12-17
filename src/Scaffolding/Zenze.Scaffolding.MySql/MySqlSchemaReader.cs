using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.MySql;

/// <summary>
/// Reads the schema of a MySQL database from information_schema: the base tables and the views asked for, with their comments, columns, primary keys
/// and foreign keys, including references to other databases.
/// The .NET types of the columns come from <see cref="MySqlTypes.GetClrType"/>.
/// </summary>
/// <param name="guidColumns">The columns holding GUIDs, as <c>[schema.]table.column</c>, read as <see cref="Guid"/> with <see cref="GuidPolicy.Manual"/>; they must be <c>char(36)</c>, <c>binary(16)</c> or <c>uuid</c></param>
/// <param name="guidPolicy">Which columns that can hold a GUID are read as <see cref="Guid"/>: <see cref="GuidPolicy.Manual"/> by default</param>
/// <param name="schemaName">The physical schema to read, or null for the current database</param>
/// <param name="tableNames">The physical tables to read, or null for every base table</param>
/// <param name="exclusions">The tables and the columns left out of the generated code, whose types are not mapped, or null for none</param>
/// <param name="viewNames">The views to read, <c>*</c> for all, or null for none</param>
public sealed class MySqlSchemaReader(IEnumerable<string>? guidColumns = null, GuidPolicy guidPolicy = GuidPolicy.Manual, string? schemaName = null, IReadOnlyList<string>? tableNames = null, SchemaExclusions? exclusions = null, IReadOnlyList<string>? viewNames = null) : ISchemaReader
{
    /// <summary>
    /// The columns holding GUIDs, as <c>[schema.]table.column</c>
    /// </summary>
    private readonly HashSet<string> _guidColumns = new(guidColumns ?? [], StringComparer.Ordinal);

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when the session has no current database, or a GUID column does not exist</exception>
    /// <exception cref="NotSupportedException">Thrown when a column type has no .NET mapping, or a GUID column is not <c>char(36)</c> or <c>binary(16)</c></exception>
    public async Task<DatabaseSchema> GetSchemaAsync(QuerySession session, CancellationToken cancellationToken = default)
    {
        //leggo il database corrente della sessione, di cui leggo lo schema
        string database = schemaName ?? await session.GetScalarAsync<string>("SELECT DATABASE()", cancellationToken: cancellationToken) ?? throw new InvalidOperationException("The session has no current database");
        Dictionary<string, object?> parameters = new() { ["@schema"] = database };

        //limito le colonne convertite ai modelli richiesti, senza leggere i tipi delle altre tabelle
        List<string> tableParameters = [];
        for (int index = 0; index < (tableNames?.Count ?? 0); index++)
        {
            string parameter = "@table" + index;
            parameters[parameter] = tableNames?[index];
            tableParameters.Add(parameter);
        }
        string tableFilterQuery = tableNames == null ? "" : tableParameters.Count == 0 ? " AND 1 = 0" : $" AND TABLE_NAME IN ({string.Join(", ", tableParameters)})";

        string viewFilterQuery = SchemaComposer.GetViewFilter("t.TABLE_TYPE = 'BASE TABLE'", "t.TABLE_NAME", viewNames, parameters);

        HashSet<string> requestedGuidColumns = new(SchemaComposer.GetGuidColumns(_guidColumns, database), StringComparer.OrdinalIgnoreCase);

        //leggo le tabelle e le viste richieste
        List<(string Name, string? Comment, bool IsView)> tables = await session.GetRowsAsync
        (
            "SELECT t.TABLE_NAME, t.TABLE_COMMENT, t.TABLE_TYPE FROM information_schema.TABLES AS t WHERE t.TABLE_SCHEMA = @schema AND t.TABLE_TYPE IN ('BASE TABLE', 'VIEW')" + viewFilterQuery + tableFilterQuery.Replace("TABLE_NAME", "t.TABLE_NAME") + " ORDER BY t.TABLE_NAME",
            reader => (reader.GetString(0), reader.GetString(2) == "VIEW" ? null : SchemaComposer.GetText(reader, 1), reader.GetString(2) == "VIEW"),
            parameters,
            cancellationToken
        );

        //leggo le colonne delle sole tabelle e delle viste richieste, perché il tipo di una colonna di un'altra vista non deve fermare la lettura
        List<(string Table, ColumnSchema Column)> columns = await session.GetRowsAsync
        (
            "SELECT c.TABLE_NAME, c.COLUMN_NAME, c.DATA_TYPE, c.COLUMN_TYPE, c.IS_NULLABLE, c.EXTRA, c.COLUMN_COMMENT, c.COLUMN_DEFAULT FROM information_schema.COLUMNS AS c "
                + "INNER JOIN information_schema.TABLES AS t ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME AND t.TABLE_TYPE IN ('BASE TABLE', 'VIEW') "
                + "WHERE c.TABLE_SCHEMA = @schema" + viewFilterQuery + tableFilterQuery.Replace("TABLE_NAME", "c.TABLE_NAME") + " ORDER BY c.TABLE_NAME, c.ORDINAL_POSITION",
            reader =>
            {
                string table = reader.GetString(0);
                string name = reader.GetString(1);
                string columnType = reader.GetString(3);
                string extra = reader.GetString(5);
                string typeName = reader.GetString(2);
                bool isGuid = requestedGuidColumns.Contains($"{table}.{name}");
                Type clrType = SchemaExclusions.GetClrType(exclusions, database, table, name, isGuid, () => MySqlTypes.GetClrType(typeName, columnType, guidPolicy, isGuid));
                bool isGenerated = extra.Contains("VIRTUAL GENERATED", StringComparison.OrdinalIgnoreCase) || extra.Contains("STORED GENERATED", StringComparison.OrdinalIgnoreCase);
                return (table, new ColumnSchema(name, columnType, clrType, reader.GetString(4) == "YES", extra.Contains("auto_increment", StringComparison.OrdinalIgnoreCase), isGenerated, SchemaComposer.GetText(reader, 6), MySqlTypes.GetEnumValues(columnType), isGenerated || extra.Contains("on update", StringComparison.OrdinalIgnoreCase), IsTextGuid: columnType.ToLowerInvariant() is "char(36)" or "uuid", IsSetOnInsert: reader.GetString(4) == "YES" || !reader.IsDBNull(7) || isGenerated || extra.Contains("auto_increment", StringComparison.OrdinalIgnoreCase)));
            },
            parameters,
            cancellationToken
        );

        //leggo le chiavi primarie, nell'ordine delle colonne nella chiave
        List<(string Table, string Column)> primaryKeys = await session.GetRowsAsync
        (
            "SELECT TABLE_NAME, COLUMN_NAME FROM information_schema.KEY_COLUMN_USAGE WHERE TABLE_SCHEMA = @schema AND CONSTRAINT_NAME = 'PRIMARY'" + tableFilterQuery + " ORDER BY TABLE_NAME, ORDINAL_POSITION",
            reader => (reader.GetString(0), reader.GetString(1)),
            parameters,
            cancellationToken
        );

        //leggo le chiavi esterne conservando anche il database delle tabelle referenziate
        List<(string Table, string Name, string Column, string ReferencedTable, string ReferencedColumn, string? ReferencedSchema)> foreignKeys = await session.GetRowsAsync
        (
            "SELECT TABLE_NAME, CONSTRAINT_NAME, COLUMN_NAME, REFERENCED_TABLE_NAME, REFERENCED_COLUMN_NAME, REFERENCED_TABLE_SCHEMA FROM information_schema.KEY_COLUMN_USAGE "
                + "WHERE TABLE_SCHEMA = @schema AND REFERENCED_TABLE_NAME IS NOT NULL" + tableFilterQuery + " ORDER BY TABLE_NAME, CONSTRAINT_NAME, ORDINAL_POSITION",
            reader => (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5) == database ? null : reader.GetString(5)),
            parameters,
            cancellationToken
        );

        //verifico le colonne GUID richieste e compongo le tabelle
        SchemaComposer.CheckGuidColumns(requestedGuidColumns, columns, database);
        return SchemaComposer.MarkViews(SchemaComposer.CreateSchema(database, [.. tables.Select(table => (table.Name, table.Comment))], columns, primaryKeys, foreignKeys), tables.Where(table => table.IsView).Select(table => table.Name));
    }
}
