using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Orm;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;

namespace Zenze.Tests;

/// <summary>
/// Protects the code generator where a mistake would only show in the projects that use it: the generated code must compile for every kind of column and table,
/// and the names must stay valid C# whatever the database names are.
/// </summary>
public sealed class CodeGeneratorTests
{
    /// <summary>
    /// Checks that a table named like a type of the conditions, which the crudders with relations import, gets the entity suffix.
    /// </summary>
    [Fact]
    public void TableNamedLikeAConditionTypeGetsTheSuffix()
    {
        DatabaseSchema schema = new("shop", [new TableSchema("operator", null, [new ColumnSchema("id", "int", typeof(int), false, true, false, null, [])], ["id"], [])]);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Shop.Data")).CreateFiles(schema);
        Assert.Contains(files, file => file.RelativePath == "Entities/Generated/OperatorEntity.g.cs");
    }

    /// <summary>
    /// Checks that a table named like the namespace of the enumerations gets the entity suffix, so its crudder does not read the namespace as a type, and the code compiles.
    /// </summary>
    [Fact]
    public void TableNamedEnumsGetsTheSuffix()
    {
        DatabaseSchema schema = new("shop", [new TableSchema("enums", null, [new ColumnSchema("id", "int", typeof(int), false, true, false, null, []), new ColumnSchema("kind", "enum('a','b')", typeof(string), false, false, false, null, ["a", "b"])], ["id"], [])]);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Shop.Data")).CreateFiles(schema);
        Assert.Contains(files, file => file.RelativePath == "Entities/Generated/EnumsEntity.g.cs");

        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "GeneratedEnums",
            files.Select(file => CSharpSyntaxTree.ParseText(file.Content, path: file.RelativePath)),
            trustedAssemblies.Append(typeof(ICrudder<>).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Diagnostic[] problems = [.. compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)];
        Assert.True(problems.Length == 0, string.Join("\n", problems.Select(problem => problem.ToString())));
    }

    /// <summary>
    /// Checks that the query mode generates only the table maps and the enumerations, which compile with Zenze.Queries alone, without Zenze.Orm.
    /// </summary>
    [Fact]
    public void QueryModeGeneratesTableMapsAndEnumsWithoutTheOrm()
    {
        DatabaseSchema schema = new("shop", [new TableSchema("orders", null, [new ColumnSchema("id", "int", typeof(int), false, true, false, null, []), new ColumnSchema("status", "enum('new','paid')", typeof(string), false, false, false, null, ["new", "paid"])], ["id"], [])]);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Shop.Data", Mode: ScaffoldMode.Query)).CreateFiles(schema);
        Assert.Equal(new[] { "Enums/OrdersEnums.g.cs", "TableMaps/OrdersTableMap.g.cs" }, files.Select(file => file.RelativePath));

        //compilo senza l'assembly di Zenze.Orm: le mappe e le enumerazioni dipendono solo da Zenze.Queries
        string ormAssembly = typeof(ICrudder<>).Assembly.Location;
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "GeneratedQuery",
            files.Select(file => CSharpSyntaxTree.ParseText(file.Content, path: file.RelativePath)),
            trustedAssemblies.Where(path => !string.Equals(Path.GetFileName(path), Path.GetFileName(ormAssembly), StringComparison.OrdinalIgnoreCase)).Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Diagnostic[] problems = [.. compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)];
        Assert.True(problems.Length == 0, string.Join("\n", problems.Select(problem => problem.ToString())));
    }

    /// <summary>
    /// Checks that the columns called like the members that describe the table (name, schema, alias, columns, primary key, has triggers) keep their name and the code compiles;
    /// the columns called like the methods of the map (get_name, build_columns, ...) get the column suffix.
    /// </summary>
    [Fact]
    public void ColumnsCalledLikeTheMembersOfTheMapCompile()
    {
        string[] names = ["id", "name", "schema", "alias", "columns", "primary_key", "has_triggers", "get_name", "get_schema", "get_alias", "get_columns", "get_primary_key", "get_has_triggers", "build_columns", "build_primary_key"];
        DatabaseSchema schema = new("shop", [new TableSchema("clashes", null, [.. names.Select(name => new ColumnSchema(name, "int", typeof(int), false, name == "id", false, null, []))], ["id"], [])]);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Shop.Data")).CreateFiles(schema);
        string map = files.Single(file => file.RelativePath == "TableMaps/ClashesTableMap.g.cs").Content;
        Assert.Contains("ColumnMap<int> Name {", map);
        Assert.Contains("ColumnMap<int> GetNameColumn {", map);
        Assert.Contains("ColumnMap<int> BuildColumnsColumn {", map);

        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "GeneratedClashes",
            files.Select(file => CSharpSyntaxTree.ParseText(file.Content, path: file.RelativePath)),
            trustedAssemblies.Append(typeof(ICrudder<>).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Diagnostic[] problems = [.. compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)];
        Assert.True(problems.Length == 0, string.Join("\n", problems.Select(problem => problem.ToString())));
    }

    /// <summary>
    /// Checks that the code generated for tables with every kind of column, composite primary keys, ENUM and generated columns, comments on more lines
    /// and names that clash with C# keywords, framework types, namespaces and generated members compiles without errors; the parts written by hand are separate empty partial classes;
    /// two tables giving the same class name are refused.
    /// </summary>
    [Fact]
    public void GeneratedCodeCompiles()
    {
        DatabaseSchema schema = new("shop", [
            new TableSchema("order_items", "Righe d'ordine & note\nsu due righe", [
                new ColumnSchema("orderId", "int unsigned", typeof(uint), false, false, false, null, []),
                new ColumnSchema("line", "smallint", typeof(short), false, false, false, null, []),
                new ColumnSchema("status", "enum('new','it''s paid','')", typeof(string), true, false, false, "Stato <riga>\r\ndella riga", ["new", "it's paid", ""]),
                new ColumnSchema("get_status", "varchar(10)", typeof(string), false, false, false, null, []),
                new ColumnSchema("class", "varchar(10)", typeof(string), false, false, false, null, []),
                new ColumnSchema("code", "char(36)", typeof(Guid), false, false, false, null, [], IsTextGuid: true),
                new ColumnSchema("hash", "char(36)", typeof(string), true, false, false, null, [], IsTextGuid: true),
                new ColumnSchema("total", "decimal(10,2)", typeof(decimal), true, false, false, null, []),
                new ColumnSchema("doubled", "decimal(11,2)", typeof(decimal), true, false, true, null, []),
                new ColumnSchema("shipped_on", "date", typeof(DateOnly), true, false, false, null, []),
                new ColumnSchema("photo", "blob", typeof(byte[]), false, false, false, null, [])],
                ["orderId", "line"], []),
            new TableSchema("task", null, [
                new ColumnSchema("id", "bigint unsigned", typeof(ulong), false, true, false, null, []),
                new ColumnSchema("kind", "enum('a','b')", typeof(string), false, false, false, null, ["a", "b"]),
                new ColumnSchema("mood", "task_mood", typeof(string), true, false, false, null, ["ok", "ko"], DbTypeName: "task_mood", DbTypeOwnerSchema: null),
                new ColumnSchema("schema", "varchar(10)", typeof(string), true, false, false, null, []),
                new ColumnSchema("tags", "text[]", typeof(string[]), true, false, false, null, []),
                new ColumnSchema("data", "jsonb", typeof(string), true, false, false, null, [], DbTypeName: "jsonb", DbTypeOwnerSchema: "pg_catalog"),
                new ColumnSchema("create", "tinyint(1)", typeof(bool), false, false, false, null, [])],
                ["id"], []),
            new TableSchema("audit_log", null, [new ColumnSchema("message", "varchar(100)", typeof(string), false, false, false, null, [])], ["message"], []),
            new TableSchema("type", null, [new ColumnSchema("cancellation_token", "int", typeof(int), false, false, false, null, [])], ["cancellation_token"], []),
            new TableSchema("system", null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, [])], ["id"], []),
            new TableSchema("shop", null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, [])], ["id"], []),
            new TableSchema("USERS", null, [new ColumnSchema("ID", "int", typeof(int), false, false, false, null, [])], ["ID"], []),
            new TableSchema("files", "Riga\rsenza a capo", [new ColumnSchema("id", "int", typeof(int), false, false, false, null, [])], ["id"], []),
            new TableSchema("i", null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, [])], ["id"], []),
            new TableSchema("wide", null, [.. Enumerable.Range(0, 70).Select(i => new ColumnSchema($"c{i}", "int", typeof(int), i == 69, false, i == 68, null, [], IsUpdatedOnUpdate: i == 67))], ["c0"], []),
            .. new[] { "clone", "copy_to", "hydrate" }.Select(name => new TableSchema(name, null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, []), .. new[] { "clone", "copy_to", "hydrate" }.Select(column => new ColumnSchema(column, "int", typeof(int), false, false, false, null, []))], ["id"], []))]);

        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Shop.Data", Singularize: true, EntityNames: new Dictionary<string, string> { ["i"] = "LetterI" })).CreateFiles(schema);

        //il nome I è quello di un tipo di Zenze (TableMapBase, ICrudder): con il suffisso predefinito si risolve, con un suffisso che dà un altro nome riservato no
        Assert.Contains(new CodeGenerator(new ScaffoldingOptions("Shop.Data")).CreateFiles(new DatabaseSchema("shop", [schema.Tables.Single(table => table.Name == "i")])), file => file.Content.Contains("class IEntity"));
        Assert.Throws<ArgumentException>(() => new CodeGenerator(new ScaffoldingOptions("Shop.Data", EntitySuffix: "TableMap")).CreateFiles(new DatabaseSchema("shop", [schema.Tables.Single(table => table.Name == "i")])));

        //compilo i file generati insieme alle librerie di Zenze e del framework
        string[] trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Generated",
            files.Select(file => CSharpSyntaxTree.ParseText(file.Content, path: file.RelativePath)),
            trustedAssemblies.Append(typeof(ICrudder<>).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Diagnostic[] problems = [.. compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)];
        Assert.True(problems.Length == 0, string.Join("\n", problems.Select(problem => problem.ToString())));

        Assert.Equal(new[] { "Entities/Generated/OrderItem.g.cs", "Entities/OrderItem.cs", "Enums/OrderItemEnums.g.cs", "TableMaps/OrderItemTableMap.g.cs", "Crudders/Generated/OrderItemCrudder.g.cs", "Crudders/OrderItemCrudder.cs" }, files.Take(6).Select(file => file.RelativePath));
        Assert.Equal("namespace Shop.Data.Entities;\n\npublic partial class OrderItem\n{\n}\n", files[1].Content);
        Assert.Contains(files, file => file.RelativePath == "Crudders/Generated/TaskEntityCrudder.g.cs");

        //il controllo dello scaffold confronta i file per intero, quindi fisso anche la riga vuota in fondo al crudder
        Assert.EndsWith("};\n\n    \n\n}\n", files.Single(file => file.RelativePath == "Crudders/Generated/TaskEntityCrudder.g.cs").Content.ReplaceLineEndings("\n"));
        Assert.Contains("public TaskEntityEnums.Kind Kind { get => field; set => SetColumn(ref field, value, 1); }", files.Single(file => file.RelativePath == "Entities/Generated/TaskEntity.g.cs").Content);
        Assert.DoesNotContain("<template>", string.Concat(files.Select(file => file.Content)));
        Assert.DoesNotContain("#region SchemaMembers", string.Concat(files.Select(file => file.Content)));
        //verifico che il crudder generato si possa creare solo dalla factory
        Assert.Contains("    private OrderItemCrudder(QuerySession session, OrderItemTableMap table, IReadOnlyList<ICrudderHook> hooks, TableMapFactory tableMapFactory) : base(session, table, hooks, tableMapFactory)", files[4].Content);
        Assert.DoesNotContain("public OrderItemCrudder(", files[4].Content);

        //scrivo come testo e leggo in entrambe le forme i GUID salvati come testo, così funzionano con qualsiasi GuidFormat della connessione
        Assert.Contains("Code = GetTextGuid(row, codeOrdinal)", files[4].Content);
        Assert.Contains("Hash = row.IsDBNull(hashOrdinal) ? null : GetGuidText(row, hashOrdinal)", files[4].Content);
        Assert.Contains("useDbValue ? Table.Code.GetDbValue(entity.Code) : entity.Code", files[4].Content);
        Assert.Contains("useDbValue ? Table.Mood.GetDbValue(entity.Mood) : entity.Mood", files.Single(file => file.RelativePath == "Crudders/Generated/TaskEntityCrudder.g.cs").Content);
        Assert.Contains("useDbValue ? Table.Data.GetDbValue(entity.Data) : entity.Data", files.Single(file => file.RelativePath == "Crudders/Generated/TaskEntityCrudder.g.cs").Content);
        string taskMap = files.Single(file => file.RelativePath == "TableMaps/TaskEntityTableMap.g.cs").Content;
        Assert.Contains("\"task_mood\", isSetOnInsert: true)", taskMap);
        Assert.Contains("null, \"jsonb\", typeSchemas == null ? \"pg_catalog\" : typeSchemas[\"pg_catalog\"]", taskMap);
        string wide = files.Single(file => file.RelativePath == "Entities/Generated/Wide.g.cs").Content;
        Assert.Contains("SetColumn(ref field, value, 69)", wide);
        Assert.DoesNotContain("_changedColumns", wide);
        Assert.Contains("EntityBase<Wide>", wide);
        Assert.Contains("public int C68 { get; internal set; }", wide);
        Assert.Equal(new[] { "TypeEntity", "SystemEntity", "ShopEntity", "User", "FileEntity", "LetterI", "Wide", "CloneEntity", "CopyToEntity", "HydrateEntity" }, files.Where(file => file.RelativePath.StartsWith("Entities/Generated/", StringComparison.Ordinal)).Skip(3).Select(file => Path.GetFileName(file.RelativePath)[..^5]));

        //aggiungo il suffisso scelto solo ai nomi in conflitto, oppure a tutti i nomi calcolati
        DatabaseSchema suffixSchema = new("shop", [new TableSchema("task", null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, [])], ["id"], []), new TableSchema("orders", null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, [])], ["id"], [])]);
        Assert.Contains(new CodeGenerator(new ScaffoldingOptions("Shop.Data", EntitySuffix: "Row")).CreateFiles(suffixSchema), file => file.RelativePath == "Entities/Generated/TaskRow.g.cs");
        Assert.Contains(new CodeGenerator(new ScaffoldingOptions("Shop.Data", EntitySuffix: "Row")).CreateFiles(suffixSchema), file => file.RelativePath == "Entities/Generated/Orders.g.cs");
        Assert.Contains(new CodeGenerator(new ScaffoldingOptions("Shop.Data", EntitySuffix: "Row", EntitySuffixPolicy: EntitySuffixPolicy.All)).CreateFiles(suffixSchema), file => file.RelativePath == "Entities/Generated/OrdersRow.g.cs");
        Assert.Throws<ArgumentException>(() => new CodeGenerator(new ScaffoldingOptions("Shop.Data", EntitySuffix: "Factory")).CreateFiles(suffixSchema));

        //rifiuto due tabelle che danno lo stesso nome a una classe, anche diverso solo nelle maiuscole
        DatabaseSchema clashing = new("shop", [new TableSchema("user", null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, [])], ["id"], []), new TableSchema("user_table_map", null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, [])], ["id"], [])]);
        Assert.Throws<InvalidOperationException>(() => new CodeGenerator(new ScaffoldingOptions("Shop.Data")).CreateFiles(clashing));
    }

    /// <summary>
    /// Checks that the writer creates the parts written by hand only when missing, overwrites the generated parts and deletes the generated files no longer produced.
    /// </summary>
    [Fact]
    public async Task WriterKeepsHandWrittenPartsAndDeletesStaleFiles()
    {
        string directory = Path.Combine(Path.GetTempPath(), "zenze-" + Guid.NewGuid().ToString("N"));
        try
        {
            await GeneratedFileWriter.SaveAsync(directory, [new GeneratedFile("Entities/User.cs", "first", true), new GeneratedFile("TableMaps/OldTableMap.g.cs", "old", false)]);
            (IReadOnlyList<string> written, IReadOnlyList<string> deleted) = await GeneratedFileWriter.SaveAsync(directory, [new GeneratedFile("Entities/User.cs", "second", true), new GeneratedFile("TableMaps/UserTableMap.g.cs", "map", false)]);

            Assert.Equal("first", await File.ReadAllTextAsync(Path.Combine(directory, "Entities", "User.cs")));
            Assert.Equal(new[] { "TableMaps/UserTableMap.g.cs" }, written);
            Assert.Equal(new[] { "TableMaps/OldTableMap.g.cs" }, deleted);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
