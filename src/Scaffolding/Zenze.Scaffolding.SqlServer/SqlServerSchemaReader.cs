using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.SqlServer;

/// <summary>
/// Reads the schema of a SQL Server database from the system catalog, for the default schema of the user (usually <c>dbo</c>): the tables and the views asked for (not the history tables of the temporal ones)
/// with their descriptions (<c>MS_Description</c>), columns, primary keys, foreign keys including references to other schemas, and whether they have triggers, also through a foreign key that changes another table in cascade.
/// Identity columns are auto-increment; computed columns, <c>rowversion</c> and the period columns of temporal tables are generated; a column of an alias type takes its system type.
/// The columns whose parameters need a type other than the one deduced from the value get it from <see cref="SqlServerTypes.GetParameterType"/>
/// </summary>
/// <param name="guidColumns">The columns asked as GUIDs, as <c>[schema.]table.column</c>: only <c>uniqueidentifier</c> columns, which are read as <see cref="Guid"/> anyway</param>
/// <param name="schemaName">The physical schema to read, or null for the default one of the user</param>
/// <param name="tableNames">The physical tables to read, or null for every table</param>
/// <param name="exclusions">The tables and the columns left out of the generated code, whose types are not mapped, or null for none</param>
/// <param name="viewNames">The views to read, <c>*</c> for all, or null for none</param>
public sealed class SqlServerSchemaReader(IEnumerable<string>? guidColumns = null, string? schemaName = null, IReadOnlyList<string>? tableNames = null, SchemaExclusions? exclusions = null, IReadOnlyList<string>? viewNames = null) : ISchemaReader
{
    /// <summary>
    /// The columns holding GUIDs, as <c>[schema.]table.column</c>
    /// </summary>
    private readonly HashSet<string> _guidColumns = new(guidColumns ?? [], StringComparer.Ordinal);

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when the user has no default schema, or a GUID column does not exist</exception>
    /// <exception cref="NotSupportedException">Thrown when a column type has no .NET mapping, or a GUID column is not <c>uniqueidentifier</c></exception>
    public async Task<DatabaseSchema> GetSchemaAsync(QuerySession session, CancellationToken cancellationToken = default)
    {
        string schema = schemaName ?? await session.GetScalarAsync<string>("SELECT SCHEMA_NAME()", cancellationToken: cancellationToken) ?? throw new InvalidOperationException("The user has no default schema");
        Dictionary<string, object?> parameters = new() { ["@schema"] = schema };

        //limito la lettura alle tabelle richieste, senza leggere i tipi delle altre
        List<string> tableParameters = [];
        for (int index = 0; index < (tableNames?.Count ?? 0); index++)
        {
            string parameter = "@table" + index;
            parameters[parameter] = tableNames?[index];
            tableParameters.Add(parameter);
        }
        string tableFilterQuery = tableNames == null ? "" : tableParameters.Count == 0 ? " AND 1 = 0" : $" AND t.name IN ({string.Join(", ", tableParameters)})";
        string tablesSourceQuery = "(SELECT object_id, schema_id, name, is_ms_shipped, 0 AS is_view FROM sys.tables WHERE temporal_type <> 1 UNION ALL SELECT object_id, schema_id, name, is_ms_shipped, 1 FROM sys.views) AS t INNER JOIN sys.schemas AS s ON s.schema_id = t.schema_id ";
        string tablesConditionQuery = "WHERE s.name = @schema AND t.is_ms_shipped = 0" + SchemaComposer.GetViewFilter("t.is_view = 0", "t.name", viewNames, parameters) + tableFilterQuery;

        HashSet<string> requestedGuidColumns = new(SchemaComposer.GetGuidColumns(_guidColumns, schema), StringComparer.OrdinalIgnoreCase);

        //cerco le tabelle con trigger, anche disabilitati perché si possono riabilitare senza rigenerare il codice, e risalgo a quelle che le cambiano in cascata con una foreign key, perché il driver somma anche quelle righe; due tabelle possono riferirsi a vicenda, quindi tengo quelle già viste
        HashSet<int> triggeredTables = [.. await session.GetRowsAsync("SELECT DISTINCT parent_id FROM sys.triggers WHERE parent_class = 1", reader => reader.GetInt32(0), cancellationToken: cancellationToken)];
        List<(int Parent, int Child)> cascades = await session.GetRowsAsync("SELECT referenced_object_id, parent_object_id FROM sys.foreign_keys WHERE delete_referential_action <> 0 OR update_referential_action <> 0", reader => (reader.GetInt32(0), reader.GetInt32(1)), cancellationToken: cancellationToken);
        Queue<int> pending = new(triggeredTables);
        while (pending.TryDequeue(out int child))
        {
            foreach ((int parent, _) in cascades.Where(cascade => cascade.Child == child && triggeredTables.Add(cascade.Parent)))
            {
                pending.Enqueue(parent);
            }
        }

        //leggo le tabelle con la descrizione
        List<(string Name, string? Comment, bool HasTriggers, bool IsView)> tables = await session.GetRowsAsync
        (
            "SELECT t.name, CAST(p.value AS nvarchar(max)), t.object_id, t.is_view FROM " + tablesSourceQuery
                + "LEFT JOIN sys.extended_properties AS p ON p.class = 1 AND p.major_id = t.object_id AND p.minor_id = 0 AND p.name = 'MS_Description' " + tablesConditionQuery + " ORDER BY t.name",
            reader => (reader.GetString(0), SchemaComposer.GetText(reader, 1), triggeredTables.Contains(reader.GetInt32(2)), reader.GetInt32(3) == 1),
            parameters,
            cancellationToken
        );

        //leggo le colonne con il tipo di sistema, anche di un tipo alias; i tipi che non ne hanno uno (ad esempio geography) tengono il loro nome
        List<(string Table, ColumnSchema Column)> columns = await session.GetRowsAsync
        (
            "SELECT t.name, c.name, COALESCE(TYPE_NAME(b.user_type_id), TYPE_NAME(c.user_type_id)), CAST(c.max_length AS int), CAST(c.precision AS int), CAST(c.scale AS int), c.is_nullable, c.is_identity, "
                + "CAST(CASE WHEN c.is_computed = 1 OR c.generated_always_type <> 0 OR TYPE_NAME(b.user_type_id) = 'timestamp' THEN 1 ELSE 0 END AS bit), CAST(CASE WHEN c.default_object_id <> 0 THEN 1 ELSE 0 END AS bit), CAST(p.value AS nvarchar(max)), "
                + "CAST(CASE WHEN COLLATIONPROPERTY(c.collation_name, 'CodePage') <> COLLATIONPROPERTY(CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS nvarchar(128)), 'CodePage') THEN 1 ELSE 0 END AS bit) FROM " + tablesSourceQuery
                + "INNER JOIN sys.columns AS c ON c.object_id = t.object_id LEFT JOIN sys.types AS b ON b.user_type_id = c.system_type_id "
                + "LEFT JOIN sys.extended_properties AS p ON p.class = 1 AND p.major_id = c.object_id AND p.minor_id = c.column_id AND p.name = 'MS_Description' " + tablesConditionQuery + " ORDER BY t.name, c.column_id",
            reader =>
            {
                string table = reader.GetString(0);
                string name = reader.GetString(1);
                string typeName = reader.GetString(2);
                string fullType = SqlServerTypes.GetFullType(typeName, reader.GetInt32(3), reader.GetInt32(4), reader.GetInt32(5));
                bool isGuid = requestedGuidColumns.Contains($"{table}.{name}");
                Type clrType = SchemaExclusions.GetClrType(exclusions, schema, table, name, isGuid, () => SqlServerTypes.GetClrType(typeName, fullType, isGuid));
                bool isNullable = reader.GetBoolean(6);
                bool isIdentity = reader.GetBoolean(7);
                bool isGenerated = reader.GetBoolean(8);

                //il driver scrive un testo non Unicode con i caratteri della collation del database: a una colonna che ne ha altri lascio il parametro Unicode, che non ne perde
                string? parameterType = reader.GetBoolean(11) ? null : SqlServerTypes.GetParameterType(typeName);

                //lo schema vuoto dice che il nome del tipo è completo: né un alias né il resolver dei tenant lo cambiano
                return (table, new ColumnSchema(name, fullType, clrType, isNullable, isIdentity, isGenerated, SchemaComposer.GetText(reader, 10), [], IsUpdatedOnUpdate: isGenerated, DbTypeName: parameterType, DbTypeOwnerSchema: parameterType == null ? null : "", IsSetOnInsert: isNullable || isIdentity || isGenerated || reader.GetBoolean(9), IsConcurrencyToken: fullType == "rowversion"));
            },
            parameters,
            cancellationToken
        );

        //leggo le chiavi primarie, nell'ordine delle colonne nella chiave
        List<(string Table, string Column)> primaryKeys = await session.GetRowsAsync
        (
            "SELECT t.name, c.name FROM " + tablesSourceQuery + "INNER JOIN sys.indexes AS i ON i.object_id = t.object_id AND i.is_primary_key = 1 INNER JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0 "
                + "INNER JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id " + tablesConditionQuery + " ORDER BY t.name, ic.key_ordinal",
            reader => (reader.GetString(0), reader.GetString(1)),
            parameters,
            cancellationToken
        );

        //leggo le chiavi esterne, anche verso altri schemi
        List<(string Table, string Name, string Column, string ReferencedTable, string ReferencedColumn, string? ReferencedSchema)> foreignKeys = await session.GetRowsAsync
        (
            "SELECT t.name, f.name, c.name, rt.name, rc.name, rs.name FROM " + tablesSourceQuery + "INNER JOIN sys.foreign_keys AS f ON f.parent_object_id = t.object_id INNER JOIN sys.foreign_key_columns AS k ON k.constraint_object_id = f.object_id "
                + "INNER JOIN sys.columns AS c ON c.object_id = k.parent_object_id AND c.column_id = k.parent_column_id INNER JOIN sys.tables AS rt ON rt.object_id = k.referenced_object_id INNER JOIN sys.schemas AS rs ON rs.schema_id = rt.schema_id "
                + "INNER JOIN sys.columns AS rc ON rc.object_id = k.referenced_object_id AND rc.column_id = k.referenced_column_id " + tablesConditionQuery + " ORDER BY t.name, f.name, k.constraint_column_id",
            reader => (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5) == schema ? null : reader.GetString(5)),
            parameters,
            cancellationToken
        );

        //verifico le colonne GUID richieste, compongo le tabelle e segno quelle con trigger
        SchemaComposer.CheckGuidColumns(requestedGuidColumns, columns, schema);
        DatabaseSchema composed = SchemaComposer.CreateSchema(schema, [.. tables.Select(table => (table.Name, table.Comment))], columns, primaryKeys, foreignKeys);
        HashSet<string> tablesWithTriggers = [.. tables.Where(table => table.HasTriggers).Select(table => table.Name)];
        return SchemaComposer.MarkViews(composed with { Tables = [.. composed.Tables.Select(table => table with { HasTriggers = tablesWithTriggers.Contains(table.Name) })] }, tables.Where(table => table.IsView).Select(table => table.Name));
    }
}
