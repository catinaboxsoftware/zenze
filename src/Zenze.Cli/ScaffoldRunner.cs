using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Queries;
using Zenze.Queries.Dialects;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.MySql;
using Zenze.Scaffolding.PostgreSql;
using Zenze.Scaffolding.Schema;
using Zenze.Scaffolding.Sqlite;
using Zenze.Scaffolding.SqlServer;

namespace Zenze.Cli;

/// <summary>
/// Runs the <c>zenze scaffold</c> command: reads the schema of the database, generates the code and writes it, then reports the names given to the tables and the files written and deleted
/// </summary>
public static class ScaffoldRunner
{
    /// <summary>
    /// Runs the command
    /// </summary>
    /// <param name="arguments">The arguments of the command</param>
    /// <param name="output">Where the report is written (e.g. the console)</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The exit code: 0 when the code is written or, with <c>--check</c>, when it matches the database; 1 when it does not</returns>
    public static async Task<int> RunAsync(ScaffoldArguments arguments, TextWriter output, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<IReadOnlyList<TableRelation>> customRelations = arguments.CustomRelationsFile == null ? [] : await TableRelationMapping.ReadAsync(arguments.CustomRelationsFile, cancellationToken);
        //leggo lo schema del database della connessione, con il driver e il lettore del database scelto; un file SQLite viene aperto in sola lettura, così un percorso sbagliato è un errore e non un database vuoto nuovo
        (DbDataSource source, SqlDialectBase dialect) = ProviderConnections.Create(arguments.Provider, arguments.ConnectionString, isReadOnly: true);
        SchemaExclusions exclusions = new(arguments.ExcludedTables ?? [], arguments.ExcludedColumns ?? []);
        ISchemaReader reader = arguments.Provider switch
        {
            "postgresql" => new PostgreSqlSchemaReader(arguments.GuidColumns, exclusions: exclusions, viewNames: arguments.Views),
            "sqlite" => new SqliteSchemaReader(arguments.GuidColumns, arguments.GuidPolicy, exclusions, arguments.Views),
            "sqlserver" => new SqlServerSchemaReader(arguments.GuidColumns, exclusions: exclusions, viewNames: arguments.Views),
            _ => new MySqlSchemaReader(arguments.GuidColumns, arguments.GuidPolicy, exclusions: exclusions, viewNames: arguments.Views)
        };
        await using DbDataSource dataSource = source;
        await using QuerySession session = new(dataSource, dialect);
        DatabaseSchema schema = await reader.GetSchemaAsync(session, cancellationToken);

        //tolgo le tabelle escluse; un nome che non è una tabella è quasi sempre un errore di battitura, quindi lo rifiuto
        IReadOnlyList<string> excludedTables = arguments.ExcludedTables ?? [];
        string[] unknownTables = [.. excludedTables.Where(excluded => schema.Tables.All(table => table.Name != excluded))];
        if (unknownTables.Length > 0) throw new InvalidOperationException($"The tables to exclude {string.Join(", ", unknownTables)} are not in the database {schema.Name}");
        string[] unknownViews = [.. (arguments.Views ?? []).Where(view => view != SchemaComposer.ALL_VIEWS && !schema.Tables.Any(table => table.IsView && table.Name == view))];
        if (unknownViews.Length > 0)
        {
            throw new InvalidOperationException($"The views {string.Join(", ", unknownViews)} are not in the database {schema.Name}");
        }
        schema = schema with { Tables = [.. schema.Tables.Where(table => !excludedTables.Contains(table.Name))] };

        //rifiuto una vista senza colonne, che il database non riesce più a leggere, invece di generare una classe vuota
        if (schema.Tables.FirstOrDefault(table => table.IsView && table.Columns.Count == 0) is { } brokenView)
        {
            throw new InvalidOperationException($"The database gives no columns for the view {brokenView.Name}, probably because a table it reads no longer exists: fix the view, or leave it out with --exclude-table {brokenView.Name}");
        }

        //raccolgo i modelli delle tabelle esterne effettivamente usate dalle chiavi e dai percorsi dichiarati
        Dictionary<string, DatabaseSchema> catalogs = new() { [schema.Name] = schema };
        Dictionary<(string Schema, string Table), TableSchema> models = [];
        Queue<(string Schema, string Table)> pending = new(schema.Tables.Select(table => (schema.Name, table.Name)));
        foreach (IReadOnlyList<TableRelation> path in customRelations)
        {
            string current = schema.Name;
            foreach (TableRelation step in path)
            {
                string from = step.SourceSchema == null ? current : SchemaAliasMapping.GetPhysicalName(step.SourceSchema, arguments.SchemaAliases);
                string to = step.TargetSchema == null ? from : SchemaAliasMapping.GetPhysicalName(step.TargetSchema, arguments.SchemaAliases);
                pending.Enqueue((from, step.SourceTable));
                pending.Enqueue((to, step.TargetTable));
                current = to;
            }
        }

        //negli altri schemi valgono solo le colonne escluse con il nome dello schema: le tabelle escluse sono quelle dello schema della connessione
        SchemaExclusions externalExclusions = new([], [.. exclusions.Columns.Where(column => column.Split('.').Length == 3)], IsExternal: true);
        HashSet<string> removedColumns = [];
        while (pending.TryDequeue(out var requested))
        {
            if (models.ContainsKey(requested) || (requested.Schema == schema.Name && excludedTables.Contains(requested.Table)))
            {
                continue;
            }
            if (!catalogs.TryGetValue(requested.Schema, out DatabaseSchema? catalog) || !catalog.Tables.Any(table => table.Name == requested.Table))
            {
                string[] externalGuidColumns = arguments.GuidColumns.Where(column =>
                {
                    string[] parts = column.Split('.');
                    return parts.Length == 3 && parts[0] == requested.Schema && string.Equals(parts[1], requested.Table, StringComparison.OrdinalIgnoreCase);
                }).ToArray();
                ISchemaReader externalReader = arguments.Provider switch
                {
                    "postgresql" => new PostgreSqlSchemaReader(externalGuidColumns, schemaName: requested.Schema, tableNames: [requested.Table], exclusions: externalExclusions),
                    "sqlserver" => new SqlServerSchemaReader(externalGuidColumns, schemaName: requested.Schema, tableNames: [requested.Table], exclusions: externalExclusions),
                    "mysql" => new MySqlSchemaReader(externalGuidColumns, guidPolicy: arguments.GuidPolicy, schemaName: requested.Schema, tableNames: [requested.Table], exclusions: externalExclusions),
                    _ => throw new NotSupportedException("SQLite scaffolding reads main only; external models must be supplied to the code generator explicitly")
                };
                DatabaseSchema selected = await externalReader.GetSchemaAsync(session, cancellationToken);
                catalog = catalog == null ? selected : catalog with { Tables = [.. catalog.Tables, .. selected.Tables] };
                catalogs[requested.Schema] = catalog;
            }
            TableSchema model = catalog.Tables.SingleOrDefault(table => table.Name == requested.Table) ?? throw new InvalidOperationException($"The relation table {requested.Schema}.{requested.Table} does not exist");
            model = (requested.Schema == schema.Name ? exclusions : externalExclusions).RemoveColumns(requested.Schema, model, arguments.Mode, removedColumns);
            models.Add(requested, model with { Schema = requested.Schema == schema.Name ? null : requested.Schema });
            foreach (ForeignKeySchema key in model.ForeignKeys)
            {
                pending.Enqueue((key.ReferencedSchema ?? requested.Schema, key.ReferencedTable));
            }
        }

        //rifiuto una colonna da escludere che nessun modello ha, quasi sempre un errore di battitura, e una a cui punta una foreign key
        string? unknownColumn = exclusions.Columns.FirstOrDefault(column => !removedColumns.Contains(column) && !excludedTables.Contains(column.Split('.')[^2]));
        if (unknownColumn != null)
        {
            throw new InvalidOperationException($"The column to exclude {unknownColumn} does not belong to a generated model");
        }
        foreach (((string modelSchema, string modelTable), TableSchema model) in models)
        {
            ForeignKeySchema? broken = model.ForeignKeys.FirstOrDefault(key => models.TryGetValue((key.ReferencedSchema ?? modelSchema, key.ReferencedTable), out TableSchema? referenced) && key.ReferencedColumns.Any(column => referenced.Columns.All(item => !string.Equals(item.Name, column, StringComparison.OrdinalIgnoreCase))));
            if (broken != null)
            {
                throw new InvalidOperationException($"The foreign key {broken.Name} of {modelTable} refers to a column of {broken.ReferencedTable} that is left out: keep the column");
            }
        }

        //rifiuto gli override qualificati che nessun modello importato ha potuto applicare
        foreach (string guid in arguments.GuidColumns.Where(column => column.Split('.').Length == 3))
        {
            string[] parts = guid.Split('.');
            bool excluded = string.Equals(parts[0], schema.Name, StringComparison.Ordinal) && excludedTables.Contains(parts[1]);
            if (!excluded && !models.Any(model => string.Equals(model.Key.Schema, parts[0], StringComparison.Ordinal) && string.Equals(model.Key.Table, parts[1], StringComparison.OrdinalIgnoreCase) && model.Value.Columns.Any(column => string.Equals(column.Name, parts[2], StringComparison.OrdinalIgnoreCase))))
            {
                throw new InvalidOperationException($"The GUID column {guid} does not belong to a generated model");
            }
        }
        schema = JsonColumns.Mark(ConcurrencyColumns.Mark(schema with { Tables = models.Values.ToArray() }, arguments.ConcurrencyColumns ?? []), arguments.JsonColumns ?? new Dictionary<string, string>());

        //genero e scrivo il codice
        ScaffoldingOptions options = new(arguments.Namespace, arguments.Singularize, arguments.EntitySuffix, arguments.EntityNames, arguments.EntitySuffixPolicy, arguments.Mode, customRelations, arguments.SchemaAliases);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(options).CreateFiles(schema);
        if (arguments.IsCheck)
        {
            //confronto il codice con quello appena generato, senza scrivere nulla
            (IReadOnlyList<string> outdated, IReadOnlyList<string> obsolete) = await GeneratedFileWriter.CompareAsync(arguments.OutputDirectory, files, arguments.Mode, cancellationToken);
            foreach (string change in outdated.Select(path => $"  to write {path}").Concat(obsolete.Select(path => $"  to delete {path}")))
            {
                await output.WriteLineAsync(change);
            }
            bool isUpToDate = outdated.Count == 0 && obsolete.Count == 0;
            await output.WriteLineAsync(isUpToDate ? $"The code in {Path.GetFullPath(arguments.OutputDirectory)} matches the database {schema.Name}" : $"The code in {Path.GetFullPath(arguments.OutputDirectory)} does not match the database {schema.Name}: run the same command without --check");
            return isUpToDate ? 0 : 1;
        }
        (IReadOnlyList<string> written, IReadOnlyList<string> deleted) = await GeneratedFileWriter.WriteAsync(arguments.OutputDirectory, files, arguments.Mode, cancellationToken);

        //riporto i nomi scelti per le tabelle, da controllare alla prima generazione, e i file scritti e cancellati
        await output.WriteLineAsync($"Database {schema.Name}: {schema.Tables.Count(table => !table.IsView)} tables" + (schema.Tables.Any(table => table.IsView) ? $" and {schema.Tables.Count(table => table.IsView)} views" : ""));
        foreach (TableSchema table in schema.Tables)
        {
            TableNames names = new(table, options, schema.Name);
            await output.WriteLineAsync($"  {(table.Schema == null ? table.Name : table.Schema + "." + table.Name)} -> {(arguments.Mode == ScaffoldMode.Orm ? names.Entity : names.TableMap)}");
        }
        await output.WriteLineAsync($"{written.Count} files written, {deleted.Count} deleted in {Path.GetFullPath(arguments.OutputDirectory)}");
        foreach (string path in deleted)
        {
            await output.WriteLineAsync($"  deleted {path}");
        }

        //in modalità query non tocco entità e crudder di una generazione precedente per l'ORM, ma li segnalo: senza Zenze.Orm non compilano
        string[] ormFolders = [.. new[] { "Entities", "Crudders", "Readers" }.Where(folder => Directory.Exists(Path.Combine(arguments.OutputDirectory, folder)))];
        if (arguments.Mode == ScaffoldMode.Query && ormFolders.Length > 0) await output.WriteLineAsync($"The {(ormFolders.Length == 1 ? "folder" : "folders")} {string.Join(" and ", ormFolders)} of a previous ORM generation {(ormFolders.Length == 1 ? "was" : "were")} left as {(ormFolders.Length == 1 ? "it is" : "they are")}: delete {(ormFolders.Length == 1 ? "it" : "them")} if the ORM is no longer used");
        return 0;
    }
}
