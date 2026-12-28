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
/// Protects the conditions, the sorting and the limit of the generated reads of related rows, and the generated read for many source entities
/// </summary>
public sealed class RelatedManyTests
{
    /// <summary>
    /// Compiles the generated code and runs checks that narrow, sort and limit the related rows, and read the related rows of many entities with chunked queries
    /// </summary>
    [Fact]
    public async Task GeneratedReadsNarrowSortAndGroupTheRelatedRows()
    {
        ColumnSchema Int(string name, bool nullable = false) => new(name, "int", typeof(int), nullable, false, false, null, []);
        TableSchema parents = new("parents", null, [Int("id")], ["id"], []);
        TableSchema children = new("children", null, [Int("id"), Int("parent_id", true), new ColumnSchema("name", "text", typeof(string), false, false, false, null, [])], ["id"], [new ForeignKeySchema("parent", ["parent_id"], "parents", ["id"])]);
        ColumnSchema Code(string name) => new(name, "character(5)", typeof(string), false, false, false, null, [], DbTypeName: "bpchar", DbTypeOwnerSchema: "pg_catalog");
        TableSchema labels = new("labels", null, [Code("code")], ["code"], []);
        TableSchema stickers = new("stickers", null, [Int("id"), Code("label_code")], ["id"], [new ForeignKeySchema("label", ["label_code"], "labels", ["code"])]);
        IReadOnlyList<GeneratedFile> files = new CodeGenerator(new ScaffoldingOptions("Many.Data")).CreateFiles(new DatabaseSchema("shop", [parents, children, labels, stickers]));
        string generated = files.Single(file => file.RelativePath == "Crudders/Generated/ParentsCrudder.g.cs").Content;
        Assert.Contains("GetRelatedChildrenListByParentIdAsync(IEnumerable<Parents> entities", generated);
        Assert.DoesNotContain("IEnumerable<Children> entities", files.Single(file => file.RelativePath == "Crudders/Generated/ChildrenCrudder.g.cs").Content);
        const string CHECKS = """
            using System;
            using System.Data;
            using System.Linq;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Many.Data.Crudders;
            using Many.Data.Entities;
            using Many.Data.TableMaps;
            using Xunit;
            using Zenze.Orm;
            using Zenze.Providers.MySql;
            using Zenze.Queries.Clauses;
            using Zenze.Queries.Modifiers;
            using Zenze.Queries.Sessions;
            using Zenze.Queries.Statements;
            using Zenze.Queries.Mapping;
            using Zenze.Queries.Predicates;
            using Zenze.Tests.Support;

            /// <summary>
            /// Verifies the generated reads of related rows without a database
            /// </summary>
            public static class ManyChecks
            {
                /// <summary>
                /// Checks the narrowing, the sorting, the limit, the grouping and the chunks
                /// </summary>
                public static async Task CheckAsync()
                {
                    DataTable rows = new();
                    rows.Columns.Add("id", typeof(int));
                    rows.Columns.Add("parent_id", typeof(int));
                    rows.Columns.Add("name", typeof(string));
                    rows.Rows.Add(10, 1, "b");
                    rows.Rows.Add(11, 2, "a");
                    rows.Rows.Add(12, 1, "c");
                    TableDbSession session = new(rows);
                    await using QuerySession querySession = new(session, MySqlDialect.Instance);
                    ParentsCrudder parents = new CrudderFactory(querySession).Create<ParentsCrudder>();

                    var all = await parents.GetRelatedChildrenListByParentIdAsync(new Parents { Id = 1 });
                    Assert.Equal(3, all.Count);
                    Assert.DoesNotContain("ORDER BY `related1`.`name`", session.Sql[0]);

                    await parents.GetRelatedChildrenListByParentIdAsync(new Parents { Id = 1 }, where: table => new PredicateCollection().AddComparison(table.Name, "b"), orderBy: table => [(table.Name, SortDirection.Descending)], limit: 5);
                    Assert.Contains("`related1`.`parent_id` = @p0 AND (`related1`.`name` = @p1)", session.Sql[1]);
                    Assert.Contains("ORDER BY `related1`.`name` DESC, `related1`.`id`", session.Sql[1]);
                    Assert.EndsWith("LIMIT 5", session.Sql[1]);

                    var lookup = await parents.GetRelatedChildrenListByParentIdAsync([new Parents { Id = 1 }, new Parents { Id = 2 }, new Parents { Id = 1 }, new Parents { Id = 3 }]);
                    Assert.Equal(3, session.Sql.Count);
                    Assert.Contains("`related1`.`parent_id` IN (@p0, @p1, @p2)", session.Sql[2]);
                    Assert.Equal(new[] { 10, 12 }, lookup[1].Select(child => child.Id));
                    Assert.Equal(new[] { 11 }, lookup[2].Select(child => child.Id));
                    Assert.Empty(lookup[3]);

                    await parents.GetRelatedChildrenListByParentIdAsync([new Parents { Id = 1 }], where: table => new PredicateCollection().AddComparison(table.Name, "b"), orderBy: table => [(table.Name, SortDirection.Ascending)]);
                    Assert.Contains("(`related1`.`name` = @p1)", session.Sql[3]);
                    Assert.Contains("ORDER BY `related1`.`name` ASC, `related1`.`id`", session.Sql[3]);

                    int before = session.Sql.Count;
                    Assert.Empty(await parents.GetRelatedChildrenListByParentIdAsync([]));
                    Assert.Equal(before, session.Sql.Count);
                    #pragma warning disable CS8620
                    await Assert.ThrowsAsync<ArgumentException>(() => parents.GetRelatedChildrenListByParentIdAsync(new List<Parents?> { new Parents { Id = 1 }, null }));
                    #pragma warning restore CS8620
                    Assert.Equal(before, session.Sql.Count);
                    //con un limite di 9 parametri leggo a blocchi di 4 valori
                    await using QuerySession smallSession = new(session, new SmallParameterLimitDialect());
                    ParentsCrudder smallParents = new CrudderFactory(smallSession).Create<ParentsCrudder>();
                    await smallParents.GetRelatedChildrenListByParentIdAsync(Enumerable.Range(1, 10).Select(id => new Parents { Id = id }));
                    Assert.Equal(before + 3, session.Sql.Count);
                    Assert.Equal(new[] { 4, 4, 2 }, new[] { before, before + 1, before + 2 }.Select(index => (session.RowParameters[index] ?? throw new InvalidOperationException()).Count));

                    //tolgo i valori ripetuti anche da una colonna con il cast, i cui valori convertiti sono espressioni diverse tra loro
                    DataTable stickerRows = new();
                    stickerRows.Columns.Add("id", typeof(int));
                    stickerRows.Columns.Add("label_code", typeof(string));
                    TableDbSession stickerSession = new(stickerRows);
                    await using QuerySession stickerQuerySession = new(stickerSession, MySqlDialect.Instance);
                    LabelsCrudder labels = new CrudderFactory(stickerQuerySession).Create<LabelsCrudder>();
                    await labels.GetRelatedStickersListByLabelCodeAsync([new Labels { Code = "A" }, new Labels { Code = "B" }, new Labels { Code = "A" }]);
                    Assert.Contains("`related1`.`label_code` IN (@p0, @p1)", stickerSession.Sql[0]);
                }
            }
            """;
        string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("ManyGenerated", files.Select(file => CSharpSyntaxTree.ParseText(file.Content, path: file.RelativePath)).Append(CSharpSyntaxTree.ParseText(CHECKS)), assemblies.Append(typeof(ICrudder<>).Assembly.Location).Append(typeof(RelatedManyTests).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)));
        MethodInfo method = Assembly.Load(stream.ToArray()).GetType("ManyChecks")?.GetMethod("CheckAsync") ?? throw new InvalidOperationException();
        await (method.Invoke(null, null) as Task ?? throw new InvalidOperationException());
    }
}
