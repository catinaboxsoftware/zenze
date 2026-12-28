using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Orm;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;

namespace Zenze.Tests;

/// <summary>
/// Protects entity-owned tracking positions when map and crudder column orders differ from the entity
/// </summary>
public sealed class ChangeTrackerMappingTests
{
    /// <summary>
    /// Updates the correct column and retains its original value after the crudder and map are scaffolded in another order
    /// </summary>
    [Fact]
    public async Task MapsColumnsToTheEntityPositionsInsteadOfCrudderPositions()
    {
        ColumnSchema id = new("id", "int", typeof(int), false, false, false, null, []);
        ColumnSchema name = new("name", "text", typeof(string), false, false, false, null, []);
        ColumnSchema amount = new("amount", "decimal", typeof(decimal), false, false, false, null, []);
        DatabaseSchema original = new("shop", [new TableSchema("ledger", null, [id, name, amount], ["id"], [])]);
        DatabaseSchema reordered = new("shop", [new TableSchema("ledger", null, [amount, id, name], ["id"], [])]);
        CodeGenerator generator = new(new ScaffoldingOptions("Tracking.Data"));
        var files = generator.CreateFiles(original).Where(file => file.RelativePath.StartsWith("Entities/", StringComparison.Ordinal)).Concat(generator.CreateFiles(reordered).Where(file => !file.RelativePath.StartsWith("Entities/", StringComparison.Ordinal)));
        const string PROBE = """
            using System;
            using System.Threading.Tasks;
            using Tracking.Data.Crudders;
            using Tracking.Data.Entities;
            using Tracking.Data.TableMaps;
            using Zenze.Orm;
            using Zenze.Providers.MySql;
            using Zenze.Queries.Clauses;
            using Zenze.Queries.Modifiers;
            using Zenze.Queries.Sessions;
            using Zenze.Queries.Statements;
            using Zenze.Queries.Mapping;
            using Zenze.Tests.Support;

            /// <summary>
            /// Exercises a tracker generated independently of the crudder and map
            /// </summary>
            public static class TrackingProbe
            {
                /// <summary>
                /// Checks map lookup, original values and the actual update assignment without a database
                /// </summary>
                /// <returns>The observed update and tracking values</returns>
                public static async Task<string> RunAsync()
                {
                    RecordingDbSession recording = new();
                    LedgerCrudder crudder = new CrudderFactory(new QuerySession(recording, MySqlDialect.Instance)).Create<LedgerCrudder>("l", "tenant");
                    Ledger entity = new();
                    bool unknownRejected = false;
                    try
                    {
                        entity.GetOriginalValue(new ColumnMap<int>(crudder.Table, "missing"));
                    }
                    catch (ArgumentException)
                    {
                        unknownRejected = true;
                    }
                    entity.Hydrate(new Ledger { Id = 7, Name = "stored", Amount = 12m });
                    entity.Name = "changed";
                    LedgerTableMap other = new("other", "archive");
                    bool changed = entity.IsColumnChanged(other.Name);
                    string old = entity.GetOriginalValue(other.Name) as string ?? throw new InvalidOperationException();
                    int count = await crudder.UpdateAsync(entity);
                    return $"{count}|{old}|{changed}|{unknownRejected}|{recording.Sql[0]}";
                }
            }
            """;

        //compilo insieme l'entità originale e il crudder riordinato per riprodurre il disallineamento che prima perdeva l'update
        string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("TrackingOrderRegression", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(PROBE)), assemblies.Append(typeof(ICrudder<>).Assembly.Location).Append(typeof(ChangeTrackerMappingTests).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        var emitted = compilation.Emit(stream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        MethodInfo method = Assembly.Load(stream.ToArray()).GetType("TrackingProbe")?.GetMethod("RunAsync") ?? throw new InvalidOperationException();
        string result = await (method.Invoke(null, null) as Task<string> ?? throw new InvalidOperationException());
        Assert.StartsWith("1|stored|True|True|", result);
        Assert.Contains("SET `name` = @p0", result);
        Assert.DoesNotContain("SET `amount`", result);
    }

    /// <summary>
    /// Embeds complete compiled templates without linking test fixtures or leaving compilation stubs
    /// </summary>
    [Fact]
    public void TemplatesAreCompleteCompiledTypesWithoutFixtureDependencies()
    {
        Assembly assembly = typeof(CodeGenerator).Assembly;
        string[] resources = assembly.GetManifestResourceNames().Where(name => name.EndsWith(".cs", StringComparison.Ordinal)).ToArray();
        Assert.Equal(6, resources.Length);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference => reference.Name is "Zenze.TestFixtures" or "Zenze.Scaffolding.Templates");
        foreach (string resource in resources)
        {
            using Stream stream = assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException();
            using StreamReader reader = new(stream);
            string text = reader.ReadToEnd();
            Type type = assembly.GetType("Zenze.Scaffolding.Templates." + Path.GetFileNameWithoutExtension(resource["Templates.".Length..])) ?? throw new InvalidOperationException();
            Assert.True(type.IsNotPublic);
            Assert.Contains("internal ", text);
            Assert.DoesNotContain("NameLength", text);
            Assert.DoesNotContain("TemplateEnums.Status", text);
            Assert.DoesNotContain("NotSupportedException", text);
            if (type.Name != "TemplateEnums") Assert.Contains("#region SchemaMembers", text);
        }
    }
}
