using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;
using static Zenze.Scaffolding.Schema.JsonColumns;

namespace Zenze.Cli;

/// <summary>
/// The arguments of the <c>zenze scaffold</c> command
/// </summary>
/// <param name="ConnectionString">The connection string of the database to read</param>
/// <param name="OutputDirectory">The directory of the generated code, one for each generated model set</param>
/// <param name="Namespace">The root namespace of the generated code</param>
/// <param name="Provider">The database: <c>mysql</c> (also for MariaDB), <c>postgresql</c>, <c>sqlite</c> or <c>sqlserver</c></param>
/// <param name="GuidColumns">The columns read as GUIDs, as <c>[schema.]table.column</c>, with <see cref="GuidPolicy.Manual"/></param>
/// <param name="GuidPolicy">Which columns that can hold a GUID are read as GUIDs</param>
/// <param name="Singularize">Whether the entity names are the English singular of the table names</param>
/// <param name="EntitySuffix">The suffix of the entity names</param>
/// <param name="EntitySuffixPolicy">Which entity names get the suffix</param>
/// <param name="EntityNames">Entity names chosen by hand, by table name</param>
/// <param name="Mode">What is generated: everything the ORM needs, or only the table maps and the enumerations for the query builder</param>
/// <param name="ExcludedTables">The tables left out of the generated code, by name, or null for none</param>
/// <param name="ExcludedColumns">The columns left out of the generated code, as <c>[schema.]table.column</c>, or null for none</param>
/// <param name="CustomRelationsFile">The optional JSON file containing ordered relation paths</param>
/// <param name="SchemaAliases">The exact physical-to-generated schema mappings, or null for none</param>
/// <param name="ConcurrencyColumns">The columns the crudders use to refuse the update of a row changed after it was read, as <c>[schema.]table.column</c> or the name alone, or null for none</param>
/// <param name="IsCheck">Whether to compare the code with the database without writing it</param>
/// <param name="Views">The views to generate for reading, <c>*</c> for all, or null for none</param>
/// <param name="JsonColumns">The type each column with JSON text is read and written as, by <c>[schema.]table.column</c>, or null for none</param>
public sealed record ScaffoldArguments(string ConnectionString, string OutputDirectory, string Namespace, string Provider, IReadOnlyList<string> GuidColumns, GuidPolicy GuidPolicy, bool Singularize, string EntitySuffix, EntitySuffixPolicy EntitySuffixPolicy, IReadOnlyDictionary<string, string> EntityNames, ScaffoldMode Mode = ScaffoldMode.Orm, IReadOnlyList<string>? ExcludedTables = null, IReadOnlyList<string>? ExcludedColumns = null, string? CustomRelationsFile = null, IReadOnlyDictionary<string, string>? SchemaAliases = null, IReadOnlyList<string>? ConcurrencyColumns = null, bool IsCheck = false, IReadOnlyList<string>? Views = null, IReadOnlyDictionary<string, string>? JsonColumns = null)
{
    /// <summary>
    /// The usage of the command, shown when the arguments are wrong
    /// </summary>
    public const string USAGE = """
        Usage: zenze scaffold --provider <name> --output <directory> --namespace <namespace> [options]

        Generates entities, table maps, crudders and enumerations from the schema of a MySQL, MariaDB, PostgreSQL, SQLite or SQL Server database,
        or only table maps and enumerations with --mode query.

        Options:
          --connection <string>       The connection string; by default the ZENZE_CONNECTION environment variable, which keeps the password out of the shell history
          --output <directory>        The directory of the generated code, one for each generated model set
          --namespace <namespace>     The root namespace: the code goes in its Entities, TableMapFactory, Crudders and Enums namespaces
          --mode <mode>               What is generated: orm (default: entities, table maps, crudders and enumerations, for Zenze.Orm)
                                      or query (only table maps and enumerations, for the query builder of Zenze.Queries)
          --provider <name>           The database, required: mysql, mariadb, postgresql, sqlite or sqlserver
          --guid-policy <policy>      Which MySQL, MariaDB and SQLite columns are Guid: manual (default: uuid, plus the --guid columns),
                                      auto (every uuid, char(36) and binary(16)) or never (uuid and char(36) as string);
                                      on SQLite also the GUID and UNIQUEIDENTIFIER types, while binary(16) and BLOB(16)
                                      stay bytes, since Microsoft.Data.Sqlite writes GUIDs as text;
                                      on PostgreSQL uuid and on SQL Server uniqueidentifier are always Guid, so auto and manual are the same and never is refused.
                                      binary(16) as Guid needs the GuidFormat of the connection that matches the stored bytes
                                      (e.g. GuidFormat=Binary16); char(36) holding text other than GUIDs needs GuidFormat=None
          --guid <[schema.]table.column>       A char(36) or binary(16) column read as Guid, with --guid-policy manual; repeatable
          --singularize               Entity names in the English singular (users gives User)
          --entity-suffix <suffix>    The suffix of the entity names (default Entity)
          --entity-suffix-policy <p>  Which entity names get the suffix: auto (default, only the names that clash with
                                      a .NET type or the namespace, e.g. Task) or all
          --entity-name <table=Name>  The entity name of a table, chosen by hand; repeatable
          --exclude-table <table>     A table left out of the generated code (e.g. the table of a migration tool); repeatable
          --exclude-column <[schema.]table.column>  A column left out of the generated code (e.g. of a type without a .NET one);
                                      it must accept NULL or have a default, and not belong to a key; repeatable
          --concurrency-column <[[schema.]table.]column>  A column that changes at every update, so that updating or deleting a row changed
                                      by someone else after it was read fails: a required integer, incremented by the crudder, or an
                                      ON UPDATE CURRENT_TIMESTAMP; the name alone means every table that has it; repeatable.
                                      A SQL Server rowversion is used without asking
          --view <name>               A view to generate, only for reading, or * for all of them; repeatable
          --json-column <[schema.]table.column=Type>  A column with JSON text read and written as an object of a type of yours,
                                      with its namespace (e.g. users.address=Shop.Models.Address); repeatable
          --check                     Writes nothing and exits with 1 when the code does not match the database, e.g. in a CI
          --custom-relations <file>   A JSON array of ordered TableRelation paths, added to the database foreign keys
          --schema-alias <from=to>    Replaces a physical schema name in generated metadata; repeatable, e.g. tenant_123=tenant_#
          --help                      Shows this usage

        An option given more times keeps its last value, except the repeatable ones.
        """;

    /// <summary>
    /// Reads the arguments of the command line
    /// </summary>
    /// <param name="args">The arguments, starting with the command name <c>scaffold</c></param>
    /// <param name="environmentConnectionString">The connection string of the environment, used when <c>--connection</c> is missing, or null</param>
    /// <returns>The arguments</returns>
    /// <exception cref="ArgumentException">Thrown when the command is not <c>scaffold</c>, an option is unknown or misses its value, or a required option is missing</exception>
    public static ScaffoldArguments Parse(IReadOnlyList<string> args, string? environmentConnectionString)
    {
        if (args.Count == 0 || args[0] != "scaffold") throw new ArgumentException("The command must be scaffold");

        //leggo le opzioni una alla volta, con il loro valore quando ne hanno uno
        string? connectionString = environmentConnectionString;
        string? outputDirectory = null;
        string? namespaceName = null;
        string? provider = null;
        List<string> guidColumns = [];
        GuidPolicy guidPolicy = GuidPolicy.Manual;
        bool singularize = false;
        string entitySuffix = "Entity";
        EntitySuffixPolicy entitySuffixPolicy = EntitySuffixPolicy.Auto;
        Dictionary<string, string> entityNames = [];
        List<string> excludedTables = [];
        List<string> excludedColumns = [];
        ScaffoldMode mode = ScaffoldMode.Orm;
        string? customRelationsFile = null;
        List<string> concurrencyColumns = [];
        bool isCheck = false;
        List<string> views = [];
        Dictionary<string, string> jsonColumns = [];
        Dictionary<string, string> schemaAliases = [];
        for (int i = 1; i < args.Count; i++)
        {
            string option = args[i];
            if (option == "--singularize")
            {
                singularize = true;
                continue;
            }
            if (option == "--check")
            {
                isCheck = true;
                continue;
            }
            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"The option {option} needs a value");
            string value = args[++i];
            switch (option)
            {
                case "--connection":
                    connectionString = value;
                    break;
                case "--output":
                    outputDirectory = value;
                    break;
                case "--namespace":
                    namespaceName = value;
                    break;
                case "--provider":
                    provider = value.ToLowerInvariant() switch
                    {
                        "mysql" or "mariadb" => "mysql",
                        "postgresql" or "postgres" => "postgresql",
                        "sqlite" => "sqlite",
                        "sqlserver" or "mssql" => "sqlserver",
                        _ => throw new ArgumentException($"The provider {value} is not supported: use mysql, mariadb, postgresql, sqlite or sqlserver")
                    };
                    break;
                case "--guid":
                    string[] guidParts = value.Split('.');
                    if (guidParts.Length is not (2 or 3) || guidParts.Any(string.IsNullOrWhiteSpace))
                    {
                        throw new ArgumentException($"The GUID column {value} must be written as [schema.]table.column");
                    }
                    guidColumns.Add(value);
                    break;
                case "--guid-policy":
                    guidPolicy = value.ToLowerInvariant() switch
                    {
                        "auto" => GuidPolicy.Auto,
                        "manual" => GuidPolicy.Manual,
                        "never" => GuidPolicy.Never,
                        _ => throw new ArgumentException($"The GUID policy {value} is unknown: use auto, manual or never")
                    };
                    break;
                case "--entity-suffix":
                    entitySuffix = value.Length > 0 && SyntaxFacts.IsValidIdentifier("A" + value) ? value : throw new ArgumentException($"The entity suffix {value} is empty or not valid in a C# name");
                    break;
                case "--entity-suffix-policy":
                    entitySuffixPolicy = value.ToLowerInvariant() switch
                    {
                        "auto" => EntitySuffixPolicy.Auto,
                        "all" => EntitySuffixPolicy.All,
                        _ => throw new ArgumentException($"The entity suffix policy {value} is unknown: use auto or all")
                    };
                    break;
                case "--mode":
                    mode = value.ToLowerInvariant() switch
                    {
                        "orm" => ScaffoldMode.Orm,
                        "query" => ScaffoldMode.Query,
                        _ => throw new ArgumentException($"The mode {value} is unknown: use orm or query")
                    };
                    break;
                case "--entity-name":
                    string[] parts = value.Split('=', 2);
                    if (parts.Length != 2 || parts[0].Length == 0 || !SyntaxFacts.IsValidIdentifier(parts[1])) throw new ArgumentException($"The entity name {value} must be written as table=Name, with a valid C# name");
                    entityNames[parts[0]] = parts[1];
                    break;
                case "--custom-relations":
                    customRelationsFile = string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("The custom relations file path is empty") : value;
                    break;
                case "--schema-alias":
                    string[] schemaParts = value.Split('=', 2);
                    if (schemaParts.Length != 2 || string.IsNullOrWhiteSpace(schemaParts[0]) || string.IsNullOrWhiteSpace(schemaParts[1]))
                    {
                        throw new ArgumentException("A schema alias must be written as physical=generated");
                    }
                    schemaAliases[SchemaAliasMapping.Validate(schemaParts[0])] = SchemaAliasMapping.Validate(schemaParts[1]);
                    break;
                case "--exclude-table":
                    excludedTables.Add(value);
                    break;
                case "--exclude-column":
                    string[] columnParts = value.Split('.');
                    if (columnParts.Length is not (2 or 3) || columnParts.Any(string.IsNullOrWhiteSpace))
                    {
                        throw new ArgumentException($"The column to exclude {value} must be written as [schema.]table.column");
                    }
                    excludedColumns.Add(value);
                    break;
                case "--view":
                    views.Add(string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("The name of a view is empty") : value);
                    break;
                case "--json-column":
                    string[] jsonParts = value.Split('=', 2);
                    if (jsonParts.Length != 2 || jsonParts[0].Split('.').Length is not (2 or 3) || jsonParts[0].Split('.').Any(string.IsNullOrWhiteSpace) || !IsTypeName(jsonParts[1]))
                    {
                        throw new ArgumentException($"The JSON column {value} must be written as [schema.]table.column=Type, with the C# name of a type and its namespace");
                    }
                    jsonColumns[jsonParts[0]] = jsonParts[1];
                    break;
                case "--concurrency-column":
                    string[] tokenParts = value.Split('.');
                    if (tokenParts.Length > 3 || tokenParts.Any(string.IsNullOrWhiteSpace))
                    {
                        throw new ArgumentException($"The concurrency column {value} must be written as [[schema.]table.]column");
                    }
                    concurrencyColumns.Add(value);
                    break;
                default:
                    throw new ArgumentException($"The option {option} is unknown");
            }
        }

        //verifico le opzioni obbligatorie
        if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentException("The connection string is missing: pass --connection or set ZENZE_CONNECTION");
        if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("The option --output is missing");
        if (string.IsNullOrWhiteSpace(namespaceName)) throw new ArgumentException("The option --namespace is missing");
        if (!namespaceName.Split('.').All(SyntaxFacts.IsValidIdentifier)) throw new ArgumentException($"The namespace {namespaceName} is not a valid C# namespace");
        if (provider == null) throw new ArgumentException("The option --provider is missing: use mysql, mariadb, postgresql, sqlite or sqlserver");

        //verifico che la policy dei GUID sia compatibile con il database e con le colonne indicate
        if (guidColumns.Count > 0 && guidPolicy != GuidPolicy.Manual) throw new ArgumentException("The --guid columns are used only with --guid-policy manual: auto reads every char(36), binary(16) and uuid column as Guid (on SQLite not binary(16)), never reads none");
        if (provider == "postgresql" && guidPolicy == GuidPolicy.Never) throw new ArgumentException("On PostgreSQL uuid columns are always Guid: Npgsql cannot read nor compare them as text");
        if (provider == "sqlserver" && guidPolicy == GuidPolicy.Never)
        {
            throw new ArgumentException("On SQL Server uniqueidentifier columns are always Guid: Microsoft.Data.SqlClient does not read them as text");
        }
        return new ScaffoldArguments(connectionString, outputDirectory, namespaceName, provider, guidColumns, guidPolicy, singularize, entitySuffix, entitySuffixPolicy, entityNames, mode, excludedTables, excludedColumns, customRelationsFile, schemaAliases, concurrencyColumns, isCheck, views, jsonColumns);
    }
}
