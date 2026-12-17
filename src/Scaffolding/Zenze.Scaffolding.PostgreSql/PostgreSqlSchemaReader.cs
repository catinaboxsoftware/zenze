using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.PostgreSql;

/// <summary>
/// Reads the schema of a PostgreSQL database from the system catalog, for the current schema of the session (the first of the search_path, usually <c>public</c>):
/// the tables (also partitioned) and the views asked for, also materialized, with their comments, columns, primary keys and foreign keys including references to other schemas.
/// Identity and serial columns are auto-increment, generated columns are generated, domains take the type of their base type, enumeration types give the values of the column.
/// The columns whose type refuses a text parameter (enumerations, json, jsonb, xml) or compares it as text (citext, character), and arrays and domains of them, get the type the generated code casts the values to.
/// The .NET types of the columns come from <see cref="PostgreSqlTypes.GetClrType"/>.
/// </summary>
/// <param name="guidColumns">The columns asked as GUIDs, as <c>[schema.]table.column</c>: only <c>uuid</c> columns, which are read as <see cref="Guid"/> anyway</param>
/// <param name="schemaName">The physical schema to read, or null for the current schema</param>
/// <param name="tableNames">The physical tables to read, or null for every base table</param>
/// <param name="exclusions">The tables and the columns left out of the generated code, whose types are not mapped, or null for none</param>
/// <param name="viewNames">The views to read, <c>*</c> for all, or null for none</param>
public sealed class PostgreSqlSchemaReader(IEnumerable<string>? guidColumns = null, string? schemaName = null, IReadOnlyList<string>? tableNames = null, SchemaExclusions? exclusions = null, IReadOnlyList<string>? viewNames = null) : ISchemaReader
{
    /// <summary>
    /// The columns holding GUIDs, as <c>[schema.]table.column</c>
    /// </summary>
    private readonly HashSet<string> _guidColumns = new(guidColumns ?? [], StringComparer.Ordinal);

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when the session has no current schema, or a GUID column does not exist</exception>
    /// <exception cref="NotSupportedException">Thrown when a column type has no .NET mapping, or a GUID column is not <c>uuid</c></exception>
    public async Task<DatabaseSchema> GetSchemaAsync(QuerySession session, CancellationToken cancellationToken = default)
    {
        //leggo lo schema corrente della sessione, di cui leggo le tabelle
        string schema = schemaName ?? await session.GetScalarAsync<string>("SELECT current_schema()", cancellationToken: cancellationToken) ?? throw new InvalidOperationException("The session has no current schema");

        Dictionary<string, object?> parameters = new() { ["@schema"] = schema };

        //limito le colonne convertite ai modelli richiesti, senza leggere i tipi delle altre tabelle
        List<string> tableParameters = [];
        for (int index = 0; index < (tableNames?.Count ?? 0); index++)
        {
            string parameter = "@table" + index;
            parameters[parameter] = tableNames?[index];
            tableParameters.Add(parameter);
        }
        string tableFilterQuery = tableNames == null ? "" : tableParameters.Count == 0 ? " AND 1 = 0" : $" AND c.relname IN ({string.Join(", ", tableParameters)})";

        string viewFilterQuery = SchemaComposer.GetViewFilter("c.relkind IN ('r', 'p')", "c.relname", viewNames, parameters);

        HashSet<string> requestedGuidColumns = new(SchemaComposer.GetGuidColumns(_guidColumns, schema), StringComparer.OrdinalIgnoreCase);

        //leggo le tabelle, anche partizionate, e le viste richieste
        List<(string Name, string? Comment, bool IsView)> tables = await session.GetRowsAsync
        (
            "SELECT c.relname, obj_description(c.oid, 'pg_class'), c.relkind IN ('v', 'm') FROM pg_class AS c INNER JOIN pg_namespace AS n ON n.oid = c.relnamespace "
                + "WHERE n.nspname = @schema AND c.relkind IN ('r', 'p', 'v', 'm') AND NOT c.relispartition" + viewFilterQuery + tableFilterQuery + " ORDER BY c.relname",
            reader => (reader.GetString(0), SchemaComposer.GetText(reader, 1), reader.GetBoolean(2)),
            parameters,
            cancellationToken
        );

        //leggo i valori delle enumerazioni per identificativo del tipo, perché due schemi possono avere enumerazioni con lo stesso nome
        List<(long Type, string Value)> enumValues = await session.GetRowsAsync
        (
            "SELECT e.enumtypid::int8, e.enumlabel FROM pg_enum AS e ORDER BY e.enumtypid, e.enumsortorder",
            reader => (reader.GetInt64(0), reader.GetString(1)),
            parameters,
            cancellationToken
        );

        //leggo le colonne delle tabelle con il tipo effettivo: quello degli elementi per gli array, quello di base per i domini, anche annidati
        List<(string Table, ColumnSchema Column)> columns = await session.GetRowsAsync
        (
            "WITH RECURSIVE resolved(oid, base, has_default) AS (SELECT oid, oid, typdefaultbin IS NOT NULL FROM pg_type WHERE typtype <> 'd' UNION ALL SELECT d.oid, r.base, d.typdefaultbin IS NOT NULL OR r.has_default FROM pg_type AS d INNER JOIN resolved AS r ON r.oid = d.typbasetype WHERE d.typtype = 'd') "
                + "SELECT c.relname, a.attname, format_type(a.atttypid, a.atttypmod), bt.typname, bt.typtype, et.oid IS NOT NULL, NOT a.attnotnull, "
                + "a.attidentity <> '' OR COALESCE(pg_get_expr(d.adbin, d.adrelid), '') LIKE 'nextval(%', a.attgenerated <> '', col_description(c.oid, a.attnum), bt.oid::int8, COALESCE(et.typnamespace, t.typnamespace) = c.relnamespace, quote_ident(COALESCE(et.typname, t.typname)), tn.nspname, d.oid IS NOT NULL OR (t.typtype = 'd' AND rs.has_default) "
                + "FROM pg_attribute AS a INNER JOIN pg_class AS c ON c.oid = a.attrelid INNER JOIN pg_namespace AS n ON n.oid = c.relnamespace "
                + "INNER JOIN pg_type AS t ON t.oid = a.atttypid LEFT JOIN pg_type AS et ON et.oid = t.typelem AND t.typcategory = 'A' "
                + "INNER JOIN pg_namespace AS tn ON tn.oid = COALESCE(et.typnamespace, t.typnamespace) INNER JOIN resolved AS rs ON rs.oid = COALESCE(et.oid, t.oid) INNER JOIN pg_type AS bt ON bt.oid = rs.base "
                + "LEFT JOIN pg_attrdef AS d ON d.adrelid = a.attrelid AND d.adnum = a.attnum "
                + "WHERE n.nspname = @schema AND c.relkind IN ('r', 'p', 'v', 'm') AND NOT c.relispartition AND a.attnum > 0 AND NOT a.attisdropped" + viewFilterQuery + tableFilterQuery + " ORDER BY c.relname, a.attnum",
            reader =>
            {
                string table = reader.GetString(0);
                string name = reader.GetString(1);
                string fullType = reader.GetString(2);
                string typeName = reader.GetString(3);
                bool isEnum = reader.GetChar(4) == 'e';
                bool isArray = reader.GetBoolean(5);
                bool isGuid = requestedGuidColumns.Contains($"{table}.{name}");
                Type clrType = SchemaExclusions.GetClrType(exclusions, schema, table, name, isGuid, () => PostgreSqlTypes.GetClrType(typeName, isEnum, isArray, fullType, isGuid));
                long typeOid = reader.GetInt64(10);
                IReadOnlyList<string> values = isEnum && !isArray ? [.. enumValues.Where(value => value.Type == typeOid).Select(value => value.Value)] : [];

                //converto char(n), anche in un dominio, a bpchar senza lunghezza, perché un cast al dominio taglierebbe in silenzio un valore troppo lungo
                bool isCharacter = typeName == "bpchar";
                string castType = isCharacter ? "pg_catalog.bpchar" : reader.GetString(12);

                //citext appartiene all'estensione, che è una sola per tutti gli schemi: come per bpchar ne scrivo il nome completo, che né un alias né il resolver dei tenant cambiano
                bool isExtension = castType == "citext";
                if (isExtension)
                {
                    castType = $"\"{reader.GetString(13).Replace("\"", "\"\"")}\".citext";
                }
                string? dbTypeName = PostgreSqlTypes.IsCastNeeded(typeName, isEnum) ? castType + (isArray ? "[]" : "") : null;

                //gli altri tipi seguono lo schema della mappa se stanno in quello della tabella
                string? dbTypeOwnerSchema = dbTypeName == null ? null : isCharacter || isExtension ? "" : reader.GetBoolean(11) ? null : reader.GetString(13);
                return (table, new ColumnSchema(name, fullType, clrType, reader.GetBoolean(6), reader.GetBoolean(7), reader.GetBoolean(8), SchemaComposer.GetText(reader, 9), values, DbTypeName: dbTypeName, DbTypeOwnerSchema: dbTypeOwnerSchema, IsUpdatedOnUpdate: reader.GetBoolean(8), IsSetOnInsert: reader.GetBoolean(6) || reader.GetBoolean(14) || reader.GetBoolean(7) || reader.GetBoolean(8)));
            },
            parameters,
            cancellationToken
        );

        //leggo le chiavi primarie, nell'ordine delle colonne nella chiave e senza le colonne INCLUDE dell'indice
        List<(string Table, string Column)> primaryKeys = await session.GetRowsAsync
        (
            "SELECT c.relname, a.attname FROM pg_index AS i INNER JOIN pg_class AS c ON c.oid = i.indrelid INNER JOIN pg_namespace AS n ON n.oid = c.relnamespace "
                + "INNER JOIN pg_attribute AS a ON a.attrelid = c.oid AND a.attnum = ANY(i.indkey) "
                + "WHERE i.indisprimary AND n.nspname = @schema AND array_position(i.indkey::int2[], a.attnum) < i.indnkeyatts" + tableFilterQuery + " ORDER BY c.relname, array_position(i.indkey::int2[], a.attnum)",
            reader => (reader.GetString(0), reader.GetString(1)),
            parameters,
            cancellationToken
        );

        //leggo le chiavi esterne anche verso altri schemi, senza le copie create per le partizioni
        List<(string Table, string Name, string Column, string ReferencedTable, string ReferencedColumn, string? ReferencedSchema)> foreignKeys = await session.GetRowsAsync
        (
            "SELECT c.relname, con.conname, a.attname, rc.relname, ra.attname, rn.nspname FROM pg_constraint AS con INNER JOIN pg_class AS c ON c.oid = con.conrelid "
                + "INNER JOIN pg_namespace AS n ON n.oid = c.relnamespace INNER JOIN pg_class AS rc ON rc.oid = con.confrelid INNER JOIN pg_namespace AS rn ON rn.oid = rc.relnamespace "
                + "CROSS JOIN LATERAL unnest(con.conkey, con.confkey) WITH ORDINALITY AS k(col, refcol, pos) "
                + "INNER JOIN pg_attribute AS a ON a.attrelid = con.conrelid AND a.attnum = k.col INNER JOIN pg_attribute AS ra ON ra.attrelid = con.confrelid AND ra.attnum = k.refcol "
                + "WHERE con.contype = 'f' AND con.conparentid = 0 AND n.nspname = @schema" + tableFilterQuery + " ORDER BY c.relname, con.conname, k.pos",
            reader => (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5) == schema ? null : reader.GetString(5)),
            parameters,
            cancellationToken
        );

        //verifico le colonne GUID richieste e compongo le tabelle
        SchemaComposer.CheckGuidColumns(requestedGuidColumns, columns, schema);
        return SchemaComposer.MarkViews(SchemaComposer.CreateSchema(schema, [.. tables.Select(table => (table.Name, table.Comment))], columns, primaryKeys, foreignKeys), tables.Where(table => table.IsView).Select(table => table.Name));
    }
}
