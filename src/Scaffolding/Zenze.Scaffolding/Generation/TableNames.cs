using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CSharp;
using Zenze.Orm;
using Zenze.Queries.Mapping;
using Zenze.Queries.Sessions;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Represents the C# names generated for a table: the entity, its enumerations, its table map, its crudder (or the reader of a view) and the property of each column
/// </summary>
public sealed class TableNames
{
    /// <summary>
    /// Holds the namespaces imported by the generated code, and by the implicit usings of a project (System.IO, System.Linq, System.Net.Http):
    /// a class named like a public type of one of them would be an ambiguous reference
    /// </summary>
    private static readonly HashSet<string> _importedNamespaces = ["System", "System.Collections.Generic", "System.Data.Common", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks", "Zenze.Orm", "Zenze.Queries.Clauses", "Zenze.Queries.Expressions", "Zenze.Queries.Modifiers", "Zenze.Queries.Predicates", "Zenze.Queries.Sessions", "Zenze.Queries.Statements", "Zenze.Queries.Mapping"];

    /// <summary>
    /// Names an entity cannot take, otherwise the generated code would not compile: the public types of the imported namespaces (e.g. <c>Task</c>, <c>Type</c>, <c>Version</c>),
    /// read from the assemblies that contain them, and the namespaces the generated code may resolve instead of the entity
    /// </summary>
    private static readonly HashSet<string> _reservedTypeNames = [.. new[] { typeof(object), typeof(Uri), typeof(Console), typeof(Parallel), typeof(Barrier), typeof(FileSystemWatcher), typeof(Enumerable), typeof(HttpClient), typeof(DbDataReader), typeof(QuerySession), typeof(TableMapBase), typeof(CrudderFactory) }
        .Select(type => type.Assembly)
        .Distinct()
        .SelectMany(assembly => assembly.GetExportedTypes())
        .Where(type => !type.IsNested && type.Namespace != null && _importedNamespaces.Contains(type.Namespace))
        .Select(type => type.Name.Split('`')[0])
        .Concat(["System", "Microsoft", "Zenze", "Entities", "TableMaps", "Crudders", "Readers", "Enums", "CopyTo", "Clone", "Hydrate"])];

    /// <summary>
    /// Names of members of the generated classes and of <see cref="object"/>: a column with one of these names gets the <c>Column</c> suffix
    /// </summary>
    private static readonly HashSet<string> _reservedMemberNames = ["Equals", "GetHashCode", "GetType", "ToString", "MemberwiseClone", "Finalize", "Create", "GetColumns", "GetPrimaryKey", "GetName", "GetSchema", "GetAlias", "GetHasTriggers", "BuildColumns", "BuildPrimaryKey", "IsColumnChanged", "ClearChangedColumns", "MarkAllColumnsChanged", "CopyTo", "Clone", "Hydrate", "DefaultSchema", "TypeSchemaReferences", "TableMaps", "GetColumnOrdinal", "GetOriginalValue", "SetOriginalValue", "SetColumn", "SetColumnChange"];

    /// <summary>
    /// Computes the names of a table
    /// </summary>
    /// <param name="table">The table</param>
    /// <param name="options">The options of the code generator</param>
    /// <param name="defaultSchema">The physical root schema used to match qualified entity names</param>
    public TableNames(TableSchema table, ScaffoldingOptions options, string? defaultSchema = null)
    {
        //scelgo il nome dell'entità: indicato a mano, oppure il nome della tabella in PascalCase, al singolare se richiesto
        string entity;
        if (options.EntityNames != null && (options.EntityNames.TryGetValue(table.Schema == null && defaultSchema == null ? table.Name : $"{table.Schema ?? defaultSchema}.{table.Name}", out string? chosen) || options.EntityNames.TryGetValue(table.Name, out chosen)))
        {
            entity = SyntaxFacts.IsValidIdentifier(chosen) ? chosen : throw new ArgumentException($"The entity name {chosen} chosen for the table {table.Name} is not a valid C# name", nameof(options));
        }
        else
        {
            entity = CodeNames.GetPascalCase(table.Name);
            if (options.Singularize) entity = CodeNames.GetSingular(entity);
            if (options.EntitySuffixPolicy == EntitySuffixPolicy.All) entity += options.EntitySuffix;
        }
        if (entity.Length == 0) throw new ArgumentException($"The table {table.Name} has no letters or digits for a C# name: choose it in EntityNames", nameof(table));
        string[] namespaceParts = options.Namespace.Split('.');
        //aggiungo il suffisso a un nome in conflitto con un tipo usato dal codice generato o con il namespace, e rifiuto un suffisso che non risolve il conflitto
        Func<string, bool> isClashing = name => new[] { name, name + "Enums", name + "TableMap", name + (table.IsView ? "Reader" : "Crudder") }.Any(typeName => _reservedTypeNames.Contains(typeName) || namespaceParts.Contains(typeName));
        if (isClashing(entity)) entity += options.EntitySuffix;
        if (isClashing(entity)) throw new ArgumentException($"The entity name {entity} of the table {table.Name} clashes with a .NET type used by the generated code or with the namespace: choose another entity suffix, or the name with EntityNames", nameof(options));
        Entity = entity;
        Enums = entity + "Enums";
        TableMap = entity + "TableMap";
        Crudder = entity + (table.IsView ? "Reader" : "Crudder");

        //scelgo il nome della proprietà di ogni colonna, evitando i nomi delle classi generate, i membri riservati e i nomi già usati
        Dictionary<string, string> properties = [];
        HashSet<string> used = [];
        foreach (ColumnSchema column in table.Columns)
        {
            string name = CodeNames.GetPascalCase(column.Name);
            if (name.Length == 0 || name == Entity || name == Enums || name == TableMap || name == Crudder || _reservedMemberNames.Contains(name)) name += "Column";
            string unique = name;
            for (int i = 2; used.Contains(unique); i++)
            {
                unique = name + i;
            }
            used.Add(unique);
            properties[column.Name] = unique;
        }

        //rinomino le colonne ENUM il cui nome coincide con un metodo della classe delle enumerazioni (GetDbValue o Get seguito dal nome di un'altra enumerazione)
        List<ColumnSchema> enumColumns = [.. table.Columns.Where(column => column.EnumValues.Count > 0)];
        foreach (ColumnSchema column in enumColumns)
        {
            string name = properties[column.Name];
            while (name == "GetDbValue" || enumColumns.Any(other => other != column && "Get" + properties[other.Name] == name) || (name != properties[column.Name] && used.Contains(name)))
            {
                name += "Column";
            }
            used.Add(name);
            properties[column.Name] = name;
        }
        Properties = properties;
    }

    /// <summary>
    /// Gets the name of the entity
    /// </summary>
    public string Entity { get; }

    /// <summary>
    /// Gets the name of the class of the enumerations of the ENUM columns
    /// </summary>
    public string Enums { get; }

    /// <summary>
    /// Gets the name of the table map
    /// </summary>
    public string TableMap { get; }

    /// <summary>
    /// Gets the name of the crudder, or of the reader of a view
    /// </summary>
    public string Crudder { get; }

    /// <summary>
    /// Gets the name of the property of each column, by column name; the same name is used in the entity and in the table map
    /// </summary>
    public IReadOnlyDictionary<string, string> Properties { get; }
}
