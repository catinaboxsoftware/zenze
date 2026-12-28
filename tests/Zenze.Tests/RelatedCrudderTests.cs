using System;
using System.Collections.Generic;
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
/// Protects generated relationship reads and their foreign key naming, conversions and schema propagation
/// </summary>
public sealed class RelatedCrudderTests
{
    /// <summary>
    /// Reads both directions of composite and enum foreign keys, uses internally created table maps with the caller schema and avoids reads for NULL foreign keys
    /// </summary>
    [Fact]
    public async Task GeneratedRelationshipMethodsReadRowsThroughTheirForeignKeys()
    {
        ColumnSchema kind = new("kind", "enum('ready','done')", typeof(string), false, false, false, null, ["ready", "done"]);
        TableSchema parents = new("parents", null, [new ColumnSchema("tenant_id", "int", typeof(int), false, false, false, null, []), new ColumnSchema("id", "int", typeof(int), false, false, false, null, []), kind, new ColumnSchema("code", "text", typeof(string), true, false, false, null, []), new ColumnSchema("manager_id", "int", typeof(int), true, false, false, null, [])], ["tenant_id", "id"], [new ForeignKeySchema("self", ["tenant_id", "manager_id"], "parents", ["tenant_id", "id"])]);
        TableSchema children = new("children", null, [new ColumnSchema("id", "int", typeof(int), false, false, false, null, []), new ColumnSchema("tenant_id", "int", typeof(int), false, false, false, null, []), new ColumnSchema("parent_id", "int", typeof(int), true, false, false, null, []), kind, new ColumnSchema("code", "text", typeof(string), true, false, false, null, [])], ["id"], [new ForeignKeySchema("parent", ["tenant_id", "parent_id"], "parents", ["tenant_id", "id"]), new ForeignKeySchema("kind", ["kind"], "parents", ["kind"]), new ForeignKeySchema("code", ["code"], "parents", ["code"]), new ForeignKeySchema("missing", ["id"], "excluded", ["id"]), new ForeignKeySchema("duplicate", ["tenant_id", "parent_id"], "parents", ["tenant_id", "id"])]);
        DatabaseSchema schema = new("shop", [parents, children]);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Related.Data", SchemaAliases: new Dictionary<string, string> { ["shop"] = "tenant_#", ["tenant_#"] = "should_not_chain" })).CreateFiles(schema);
        const string CHECKS = """
            using System;
            using System.Data;
            using System.Threading.Tasks;
            using Related.Data.Crudders;
            using Related.Data.Entities;
            using Related.Data.Enums;
            using Related.Data.TableMaps;
            using Xunit;
            using Zenze.Orm;
            using Zenze.Providers.MySql;
            using Zenze.Queries.Clauses;
            using Zenze.Queries.Modifiers;
            using Zenze.Queries.Sessions;
            using Zenze.Queries.Statements;
            using Zenze.Queries.Mapping;
            using Zenze.Tests.Support;

            /// <summary>
            /// Verifies generated relationship queries without a database
            /// </summary>
            public static class RelatedChecks
            {
                /// <summary>
                /// Checks related rows, conversions, nullable keys and runtime schemas
                /// </summary>
                public static async Task CheckAsync()
                {
                    DataTable parentRows = new();
                    parentRows.Columns.Add("tenant_id", typeof(int));
                    parentRows.Columns.Add("id", typeof(int));
                    parentRows.Columns.Add("kind", typeof(string));
                    parentRows.Columns.Add("manager_id", typeof(int));
                    parentRows.Columns.Add("code", typeof(string));
                    parentRows.Rows.Add(3, 7, "ready", null, null);
                    TableDbSession parentSession = new(parentRows);
                    await using QuerySession parentQuerySession = new(parentSession, MySqlDialect.Instance);
                    CrudderFactory parentFactory = new(parentQuerySession, new TableMapFactory(parentQuerySession, "tenant"));
                    ChildrenCrudder children = parentFactory.Create<ChildrenCrudder>("c", "shared");
                    Assert.Equal("tenant_#", ParentsTableMap.DefaultSchema);
                    Assert.Equal("tenant_#", new TableMapFactory().Create<ParentsTableMap>().GetSchema());
                    Assert.Equal("tenant_#", new TableMapFactory().Create<ParentsTableMap>("x").GetSchema());
                    Assert.Null(new TableMapFactory().Create<ParentsTableMap>(null, (string?)null).GetSchema());
                    CrudderFactory resolvedFactory = new(parentQuerySession, new TableMapFactory(parentQuerySession, null, context => context.SchemaReference == "tenant_#" ? "tenant_777" : context.SchemaReference));
                    Assert.Equal("tenant_777", resolvedFactory.TableMapFactory.Create<ParentsTableMap>().GetSchema());
                    Assert.Equal("tenant_777", resolvedFactory.Create<ParentsCrudder>().Table.GetSchema());
                    Children child = new() { Id = 1, TenantId = 3, ParentId = 7, Kind = ChildrenEnums.Kind.Ready };
                    Parents? parent = await children.GetRelatedParentsByTenantIdParentIdAsync(child);
                    Assert.NotNull(parent);
                    Assert.Equal(7, parent.Id);
                    Assert.Contains("FROM `shared`.`parents` AS `related1` WHERE `related1`.`tenant_id` = @p0 AND `related1`.`id` = @p1", parentSession.Sql[0]);
                    Assert.EndsWith("LIMIT 2", parentSession.Sql[0]);
                    parent = await children.GetRelatedParentsByKindAsync(child);
                    Assert.NotNull(parent);
                    Assert.Contains("WHERE `related1`.`kind` = @p0", parentSession.Sql[1]);
                    Assert.Equal("ready", Assert.Single(parentSession.RowParameters[1] ?? throw new InvalidOperationException()).Value);
                    child.ParentId = null;
                    Assert.Null(await children.GetRelatedParentsByTenantIdParentIdAsync(child));
                    Assert.Equal(2, parentSession.Sql.Count);

                    DataTable childRows = new();
                    childRows.Columns.Add("id", typeof(int));
                    childRows.Columns.Add("tenant_id", typeof(int));
                    childRows.Columns.Add("parent_id", typeof(int));
                    childRows.Columns.Add("kind", typeof(string));
                    childRows.Columns.Add("code", typeof(string));
                    childRows.Rows.Add(1, 3, 7, "ready", null);
                    childRows.Rows.Add(2, 3, 7, "ready", null);
                    TableDbSession childSession = new(childRows);
                    await using QuerySession childQuerySession = new(childSession, MySqlDialect.Instance);
                    ParentsCrudder parents = new CrudderFactory(childQuerySession, new TableMapFactory(childQuerySession, "tenant")).Create<ParentsCrudder>("p", "children_schema");
                    var related = await parents.GetRelatedChildrenListByTenantIdParentIdAsync(parent);
                    Assert.Equal(2, related.Count);
                    Assert.Equal(ChildrenEnums.Kind.Ready, related[0].Kind);
                    Assert.Contains("FROM `children_schema`.`children` AS `related1` WHERE `related1`.`tenant_id` = @p0 AND `related1`.`parent_id` = @p1", childSession.Sql[0]);
                    await parents.GetRelatedChildrenListByKindAsync(parent);
                    Assert.Contains("WHERE `related1`.`kind` = @p0", childSession.Sql[1]);
                    Assert.Null(await parents.GetRelatedParentsByTenantIdManagerIdAsync(parent));
                    Assert.Empty(await parents.GetRelatedChildrenListByCodeAsync(parent));
                    Assert.Equal(2, childSession.Sql.Count);
                    child.ParentId = 7;
                    children = parentFactory.Create<ChildrenCrudder>(null, null);
                    await children.GetRelatedParentsByTenantIdParentIdAsync(child);
                    Assert.Contains("FROM `parents` AS `related1` WHERE", parentSession.Sql[2]);
                }
            }
            """;

        //compilo ed eseguo il codice generato senza database, verificando il contratto pubblico e le query osservate dalla sessione
        string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("RelatedGenerated", files.Select(file => CSharpSyntaxTree.ParseText(file.Content, path: file.RelativePath)).Append(CSharpSyntaxTree.ParseText(CHECKS)), assemblies.Append(typeof(ICrudder<>).Assembly.Location).Append(typeof(RelatedCrudderTests).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)));
        MethodInfo method = Assembly.Load(stream.ToArray()).GetType("RelatedChecks")?.GetMethod("CheckAsync") ?? throw new InvalidOperationException();
        await (method.Invoke(null, null) as Task ?? throw new InvalidOperationException());
    }

    /// <summary>
    /// Rejects foreign keys whose ordered column names produce the same relationship method name
    /// </summary>
    [Fact]
    public void RejectsAmbiguousCompositeRelationshipNames()
    {
        TableSchema parent = new("parents", null, [new ColumnSchema("first", "int", typeof(int), false, false, false, null, []), new ColumnSchema("second", "int", typeof(int), false, false, false, null, [])], ["first", "second"], []);
        TableSchema child = new("children", null, [.. new[] { "id", "a_b", "c", "a", "b_c" }.Select(name => new ColumnSchema(name, "int", typeof(int), false, false, false, null, []))], ["id"], [new ForeignKeySchema("one", ["a_b", "c"], "parents", ["first", "second"]), new ForeignKeySchema("two", ["a", "b_c"], "parents", ["first", "second"])]);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => new CodeGenerator(new ScaffoldingOptions("Related.Data")).CreateFiles(new DatabaseSchema("shop", [parent, child])));
        Assert.Contains("both give the relationship method", error.Message);
    }
}
