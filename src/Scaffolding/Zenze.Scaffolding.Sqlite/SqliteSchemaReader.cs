using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries.Sessions;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.Sqlite;

/// <summary>
/// Reads the schema of the <c>main</c> database of a SQLite connection: the tables and the views asked for (not the virtual tables and the internal <c>sqlite_</c> tables)
/// with their columns, primary keys and foreign keys. SQLite has no comments nor enumerations.
/// A single <c>INTEGER PRIMARY KEY</c> column of a table with rowid is auto-increment, since it is the rowid, unless SQLite gives the key an index (e.g. <c>INTEGER PRIMARY KEY DESC</c>);
/// the generated columns (VIRTUAL or STORED) are generated. The GUID columns are written and read as <see cref="Guid"/>, which Microsoft.Data.Sqlite stores as uppercase text.
/// The primary key columns are not nullable, also when SQLite would accept NULL in them for compatibility.
/// The .NET types of the columns come from <see cref="SqliteTypes.GetClrType"/>.
/// </summary>
/// <param name="guidColumns">The columns holding GUIDs, as <c>[schema.]table.column</c>, read as <see cref="Guid"/> with <see cref="GuidPolicy.Manual"/>; they must be declared with a type that can hold a GUID</param>
/// <param name="guidPolicy">Which columns that can hold a GUID are read as <see cref="Guid"/>: <see cref="GuidPolicy.Manual"/> by default</param>
/// <param name="exclusions">The tables and the columns left out of the generated code, whose types are not mapped, or null for none</param>
/// <param name="viewNames">The views to read, <c>*</c> for all, or null for none</param>
public sealed class SqliteSchemaReader(IEnumerable<string>? guidColumns = null, GuidPolicy guidPolicy = GuidPolicy.Manual, SchemaExclusions? exclusions = null, IReadOnlyList<string>? viewNames = null) : ISchemaReader
{
    /// <summary>
    /// Holds the name SQLite gives to the database of the connection
    /// </summary>
    private const string MAIN = "main";

    /// <summary>
    /// Holds the columns holding GUIDs, as <c>[schema.]table.column</c>
    /// </summary>
    private readonly HashSet<string> _guidColumns = new(guidColumns ?? [], StringComparer.Ordinal);

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when a GUID column does not exist</exception>
    /// <exception cref="NotSupportedException">Thrown when a column has no declared type, or a GUID column has a type that cannot hold a GUID</exception>
    public async Task<DatabaseSchema> GetSchemaAsync(QuerySession session, CancellationToken cancellationToken = default)
    {
        HashSet<string> requestedGuidColumns = new(SchemaComposer.GetGuidColumns(_guidColumns, MAIN), StringComparer.OrdinalIgnoreCase);

        Dictionary<string, object?> parameters = [];
        string viewFilterQuery = SchemaComposer.GetViewFilter("t.type = 'table'", "t.name", viewNames, parameters);

        //leggo le viste richieste e le tabelle ordinarie del database principale, indicando quelle la cui chiave primaria ha un indice: le tabelle senza rowid e quelle con una chiave che non è il rowid (anche INTEGER PRIMARY KEY DESC), che quindi il database non genera
        List<(string Name, bool HasKeyIndex, bool IsView)> tables = await session.GetRowsAsync
        (
            $"SELECT t.name, EXISTS (SELECT 1 FROM pragma_index_list(t.name, t.schema) AS i WHERE i.origin = 'pk'), t.type = 'view' FROM pragma_table_list AS t "
                + $"WHERE t.schema = '{MAIN}' AND t.type IN ('table', 'view') AND t.name NOT LIKE 'sqlite\\_%' ESCAPE '\\'" + viewFilterQuery + " ORDER BY t.name",
            reader => (reader.GetString(0), reader.GetInt64(1) != 0, reader.GetInt64(2) != 0),
            parameters,
            cancellationToken
        );

        //leggo le colonne con il tipo dichiarato, la posizione nella chiave primaria e se sono generate (hidden 2 e 3), nell'ordine della tabella
        List<(string Table, string Name, string Type, bool NotNull, int KeyPosition, bool IsGenerated, bool HasDefault)> rawColumns = await session.GetRowsAsync
        (
            $"SELECT t.name, c.name, c.type, c.\"notnull\", c.pk, c.hidden, c.dflt_value FROM pragma_table_list AS t, pragma_table_xinfo(t.name, t.schema) AS c "
                + $"WHERE t.schema = '{MAIN}' AND t.type IN ('table', 'view') AND t.name NOT LIKE 'sqlite\\_%' ESCAPE '\\'" + viewFilterQuery + " ORDER BY t.name, c.cid",
            reader => (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3) != 0, (int)reader.GetInt64(4), reader.GetInt64(5) is 2 or 3, !reader.IsDBNull(6)),
            parameters,
            cancellationToken
        );

        //leggo le chiavi esterne, con le colonne nell'ordine della chiave; la colonna riferita manca quando la chiave punta alla chiave primaria
        List<(string Table, long Id, string Column, string ReferencedTable, string? ReferencedColumn)> rawForeignKeys = await session.GetRowsAsync
        (
            $"SELECT t.name, f.id, f.\"from\", f.\"table\", f.\"to\" FROM pragma_table_list AS t, pragma_foreign_key_list(t.name, t.schema) AS f "
                + $"WHERE t.schema = '{MAIN}' AND t.type = 'table' AND t.name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY t.name, f.id, f.seq",
            reader => (reader.GetString(0), reader.GetInt64(1), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4)),
            null,
            cancellationToken
        );

        //ricavo le chiavi primarie, nell'ordine della chiave
        List<(string Table, string Column)> primaryKeys = [.. rawColumns.Where(column => column.KeyPosition > 0).OrderBy(column => column.Table, StringComparer.Ordinal).ThenBy(column => column.KeyPosition).Select(column => (column.Table, column.Name))];

        //compongo le colonne: la sola colonna INTEGER della chiave, senza un indice della chiave, è il rowid, generato dal database
        List<(string Table, ColumnSchema Column)> columns = [.. rawColumns.Select(column =>
        {
            bool isGuid = requestedGuidColumns.Contains($"{column.Table}.{column.Name}");

            //di una colonna calcolata di una vista SQLite dà solo l'affinità, e INT vuol dire un intero di qualsiasi misura
            string type = column.Type == "INT" && tables.Single(table => table.Name == column.Table).IsView ? "INTEGER" : column.Type;
            Type clrType = SchemaExclusions.GetClrType(exclusions, MAIN, column.Table, column.Name, isGuid, () => SqliteTypes.GetClrType(type, guidPolicy, isGuid));
            bool isRowid = column.KeyPosition > 0 && string.Equals(column.Type.Trim(), "INTEGER", StringComparison.OrdinalIgnoreCase)
                && !tables.Single(table => table.Name == column.Table).HasKeyIndex && primaryKeys.Count(key => key.Table == column.Table) == 1;
            bool isNullable = !column.NotNull && column.KeyPosition == 0;
            return (column.Table, new ColumnSchema(column.Name, column.Type, clrType, isNullable, isRowid, column.IsGenerated, null, [], IsUpdatedOnUpdate: column.IsGenerated, IsSetOnInsert: isNullable || column.HasDefault || isRowid || column.IsGenerated));
        })];

        //compongo le chiavi esterne, dando un nome a ciascuna perché SQLite non li espone, e completando le colonne riferite con la chiave primaria della tabella riferita
        List<(string Table, string Name, string Column, string ReferencedTable, string ReferencedColumn, string? ReferencedSchema)> foreignKeys = [];
        foreach (IGrouping<(string Table, long Id), (string Table, long Id, string Column, string ReferencedTable, string? ReferencedColumn)> key in rawForeignKeys.GroupBy(key => (key.Table, key.Id)))
        {
            List<string> referencedKey = [.. primaryKeys.Where(column => string.Equals(column.Table, key.First().ReferencedTable, StringComparison.OrdinalIgnoreCase)).Select(column => column.Column)];
            int position = 0;
            foreach ((string table, long id, string column, string referencedTable, string? referencedColumn) in key)
            {
                string referenced = referencedColumn ?? (position < referencedKey.Count ? referencedKey[position] : throw new InvalidOperationException($"The foreign key {id} of {table} refers to the primary key of {referencedTable}, which does not have its columns"));
                foreignKeys.Add((table, $"fk_{table}_{id}", column, referencedTable, referenced, null));
                position++;
            }
        }

        //verifico le colonne GUID richieste e compongo le tabelle
        SchemaComposer.CheckGuidColumns(requestedGuidColumns, columns, MAIN);
        return SchemaComposer.MarkViews(SchemaComposer.CreateSchema(MAIN, [.. tables.Select(table => (table.Name, (string?)null))], columns, primaryKeys, foreignKeys), tables.Where(table => table.IsView).Select(table => table.Name));
    }
}
