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
/// the tables (also partitioned, not the views) with their comments, columns, primary keys and foreign keys towards tables of the same schema.
/// Identity and serial columns are auto-increment, generated columns are generated, domains take the type of their base type, enumeration types give the values of the column.
/// The columns whose type refuses a text parameter (enumerations, json, jsonb, xml, and arrays and domains of them) get the type the generated code casts the values to.
/// The .NET types of the columns come from <see cref="PostgreSqlTypes.GetClrType"/>.
/// </summary>
/// <param name="guidColumns">The columns asked as GUIDs, as <c>table.column</c>: only <c>uuid</c> columns, which are read as <see cref="Guid"/> anyway</param>
public sealed class PostgreSqlSchemaReader(IEnumerable<string>? guidColumns = null) : ISchemaReader
{
    /// <summary>
    /// The columns holding GUIDs, as <c>table.column</c>
    /// </summary>
    private readonly HashSet<string> _guidColumns = new(guidColumns ?? [], StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Thrown when the session has no current schema, or a GUID column does not exist</exception>
    /// <exception cref="NotSupportedException">Thrown when a column type has no .NET mapping, or a GUID column is not <c>uuid</c></exception>
    public async Task<DatabaseSchema> GetSchemaAsync(QuerySession session, CancellationToken cancellationToken = default)
    {
        //leggo lo schema corrente della sessione, di cui leggo le tabelle
        string schema = await session.GetScalarAsync<string>("SELECT current_schema()", cancellationToken: cancellationToken) ?? throw new InvalidOperationException("The session has no current schema");

        //leggo le tabelle, anche partizionate, escludendo le viste
        List<(string Name, string? Comment)> tables = await session.GetRowsAsync
        (
            "SELECT c.relname, obj_description(c.oid, 'pg_class') FROM pg_class AS c INNER JOIN pg_namespace AS n ON n.oid = c.relnamespace "
                + "WHERE n.nspname = current_schema() AND c.relkind IN ('r', 'p') AND NOT c.relispartition ORDER BY c.relname",
            reader => (reader.GetString(0), SchemaComposer.GetText(reader, 1)),
            null,
            cancellationToken
        );

        //leggo i valori delle enumerazioni per identificativo del tipo, perché due schemi possono avere enumerazioni con lo stesso nome
        List<(long Type, string Value)> enumValues = await session.GetRowsAsync
        (
            "SELECT e.enumtypid::int8, e.enumlabel FROM pg_enum AS e ORDER BY e.enumtypid, e.enumsortorder",
            reader => (reader.GetInt64(0), reader.GetString(1)),
            null,
            cancellationToken
        );

        //leggo le colonne delle tabelle con il tipo effettivo: quello degli elementi per gli array, quello di base per i domini, anche annidati
        List<(string Table, ColumnSchema Column)> columns = await session.GetRowsAsync
        (
            "WITH RECURSIVE resolved(oid, base) AS (SELECT oid, oid FROM pg_type WHERE typtype <> 'd' UNION ALL SELECT d.oid, r.base FROM pg_type AS d INNER JOIN resolved AS r ON r.oid = d.typbasetype WHERE d.typtype = 'd') "
                + "SELECT c.relname, a.attname, format_type(a.atttypid, a.atttypmod), bt.typname, bt.typtype, et.oid IS NOT NULL, NOT a.attnotnull, "
                + "a.attidentity <> '' OR COALESCE(pg_get_expr(d.adbin, d.adrelid), '') LIKE 'nextval(%', a.attgenerated <> '', col_description(c.oid, a.attnum), bt.oid::int8, COALESCE(et.typnamespace, t.typnamespace) = c.relnamespace "
                + "FROM pg_attribute AS a INNER JOIN pg_class AS c ON c.oid = a.attrelid INNER JOIN pg_namespace AS n ON n.oid = c.relnamespace "
                + "INNER JOIN pg_type AS t ON t.oid = a.atttypid LEFT JOIN pg_type AS et ON et.oid = t.typelem AND t.typcategory = 'A' "
                + "INNER JOIN resolved AS rs ON rs.oid = COALESCE(et.oid, t.oid) INNER JOIN pg_type AS bt ON bt.oid = rs.base "
                + "LEFT JOIN pg_attrdef AS d ON d.adrelid = a.attrelid AND d.adnum = a.attnum "
                + "WHERE n.nspname = current_schema() AND c.relkind IN ('r', 'p') AND NOT c.relispartition AND a.attnum > 0 AND NOT a.attisdropped ORDER BY c.relname, a.attnum",
            reader =>
            {
                string table = reader.GetString(0);
                string name = reader.GetString(1);
                string fullType = reader.GetString(2);
                string typeName = reader.GetString(3);
                bool isEnum = reader.GetChar(4) == 'e';
                bool isArray = reader.GetBoolean(5);
                Type clrType = PostgreSqlTypes.GetClrType(typeName, isEnum, isArray, fullType, _guidColumns.Contains($"{table}.{name}"));
                long typeOid = reader.GetInt64(10);
                IReadOnlyList<string> values = isEnum && !isArray ? [.. enumValues.Where(value => value.Type == typeOid).Select(value => value.Value)] : [];
                string? castTypeName = PostgreSqlTypes.IsCastNeeded(typeName, isEnum) ? fullType : null;
                return (table, new ColumnSchema(name, fullType, clrType, reader.GetBoolean(6), reader.GetBoolean(7), reader.GetBoolean(8), SchemaComposer.GetText(reader, 9), values, CastTypeName: castTypeName, IsCastTypeInTableSchema: castTypeName != null && reader.GetBoolean(11)));
            },
            null,
            cancellationToken
        );

        //leggo le chiavi primarie, nell'ordine delle colonne nella chiave e senza le colonne INCLUDE dell'indice
        List<(string Table, string Column)> primaryKeys = await session.GetRowsAsync
        (
            "SELECT c.relname, a.attname FROM pg_index AS i INNER JOIN pg_class AS c ON c.oid = i.indrelid INNER JOIN pg_namespace AS n ON n.oid = c.relnamespace "
                + "INNER JOIN pg_attribute AS a ON a.attrelid = c.oid AND a.attnum = ANY(i.indkey) "
                + "WHERE i.indisprimary AND n.nspname = current_schema() AND array_position(i.indkey::int2[], a.attnum) < i.indnkeyatts ORDER BY c.relname, array_position(i.indkey::int2[], a.attnum)",
            reader => (reader.GetString(0), reader.GetString(1)),
            null,
            cancellationToken
        );

        //leggo le chiavi esterne verso tabelle dello stesso schema, le sole che il codice generato può collegare, senza le copie create per le partizioni
        List<(string Table, string Name, string Column, string ReferencedTable, string ReferencedColumn)> foreignKeys = await session.GetRowsAsync
        (
            "SELECT c.relname, con.conname, a.attname, rc.relname, ra.attname FROM pg_constraint AS con INNER JOIN pg_class AS c ON c.oid = con.conrelid "
                + "INNER JOIN pg_namespace AS n ON n.oid = c.relnamespace INNER JOIN pg_class AS rc ON rc.oid = con.confrelid "
                + "CROSS JOIN LATERAL unnest(con.conkey, con.confkey) WITH ORDINALITY AS k(col, refcol, pos) "
                + "INNER JOIN pg_attribute AS a ON a.attrelid = con.conrelid AND a.attnum = k.col INNER JOIN pg_attribute AS ra ON ra.attrelid = con.confrelid AND ra.attnum = k.refcol "
                + "WHERE con.contype = 'f' AND con.conparentid = 0 AND n.nspname = current_schema() AND rc.relnamespace = c.relnamespace ORDER BY c.relname, con.conname, k.pos",
            reader => (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)),
            null,
            cancellationToken
        );

        //verifico le colonne GUID richieste e compongo le tabelle
        SchemaComposer.CheckGuidColumns(_guidColumns, columns, schema);
        return SchemaComposer.CreateSchema(schema, tables, columns, primaryKeys, foreignKeys);
    }
}
