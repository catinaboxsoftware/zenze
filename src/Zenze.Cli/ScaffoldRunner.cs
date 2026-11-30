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
    /// <returns>The exit code: 0 when the code is written</returns>
    public static async Task<int> RunAsync(ScaffoldArguments arguments, TextWriter output, CancellationToken cancellationToken = default)
    {
        //leggo lo schema del database della connessione, con il driver e il lettore del database scelto; un file SQLite viene aperto in sola lettura, così un percorso sbagliato è un errore e non un database vuoto nuovo
        (DbDataSource source, SqlDialectBase dialect) = ProviderConnections.Create(arguments.Provider, arguments.ConnectionString, isReadOnly: true);
        ISchemaReader reader = arguments.Provider switch
        {
            "postgresql" => new PostgreSqlSchemaReader(arguments.GuidColumns),
            "sqlite" => new SqliteSchemaReader(arguments.GuidColumns, arguments.GuidPolicy),
            _ => new MySqlSchemaReader(arguments.GuidColumns, arguments.GuidPolicy)
        };
        await using DbDataSource dataSource = source;
        await using QuerySession session = new(dataSource, dialect);
        DatabaseSchema schema = await reader.GetSchemaAsync(session, cancellationToken);

        //tolgo le tabelle escluse; un nome che non è una tabella è quasi sempre un errore di battitura, quindi lo rifiuto
        IReadOnlyList<string> excludedTables = arguments.ExcludedTables ?? [];
        string[] unknownTables = [.. excludedTables.Where(excluded => schema.Tables.All(table => table.Name != excluded))];
        if (unknownTables.Length > 0) throw new InvalidOperationException($"The tables to exclude {string.Join(", ", unknownTables)} are not in the database {schema.Name}");
        schema = schema with { Tables = [.. schema.Tables.Where(table => !excludedTables.Contains(table.Name))] };

        //genero e scrivo il codice
        ScaffoldingOptions options = new(arguments.Namespace, arguments.Singularize, arguments.EntitySuffix, arguments.EntityNames, arguments.EntitySuffixPolicy, arguments.Mode);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(options).CreateFiles(schema);
        (IReadOnlyList<string> written, IReadOnlyList<string> deleted) = await GeneratedFileWriter.WriteAsync(arguments.OutputDirectory, files, arguments.Mode, cancellationToken);

        //riporto i nomi scelti per le tabelle, da controllare alla prima generazione, e i file scritti e cancellati
        await output.WriteLineAsync($"Database {schema.Name}: {schema.Tables.Count} tables");
        foreach (TableSchema table in schema.Tables)
        {
            TableNames names = new(table, options);
            await output.WriteLineAsync($"  {table.Name} -> {(arguments.Mode == ScaffoldMode.Orm ? names.Entity : names.TableMap)}");
        }
        await output.WriteLineAsync($"{written.Count} files written, {deleted.Count} deleted in {Path.GetFullPath(arguments.OutputDirectory)}");
        foreach (string path in deleted)
        {
            await output.WriteLineAsync($"  deleted {path}");
        }

        //in modalità query non tocco entità e crudder di una generazione precedente per l'ORM, ma li segnalo: senza Zenze.Orm non compilano
        string[] ormFolders = [.. new[] { "Entities", "Crudders" }.Where(folder => Directory.Exists(Path.Combine(arguments.OutputDirectory, folder)))];
        if (arguments.Mode == ScaffoldMode.Query && ormFolders.Length > 0) await output.WriteLineAsync($"The {(ormFolders.Length == 1 ? "folder" : "folders")} {string.Join(" and ", ormFolders)} of a previous ORM generation {(ormFolders.Length == 1 ? "was" : "were")} left as {(ormFolders.Length == 1 ? "it is" : "they are")}: delete {(ormFolders.Length == 1 ? "it" : "them")} if the ORM is no longer used");
        return 0;
    }
}
