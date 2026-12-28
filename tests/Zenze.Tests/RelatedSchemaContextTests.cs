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
/// Protects context propagation through generated internal and cross-schema relation paths
/// </summary>
public sealed class RelatedSchemaContextTests
{
    /// <summary>
    /// Resolves forward and inverse cross-schema steps with their actual preceding maps on the source session
    /// </summary>
    [Fact]
    public async Task ResolvesEveryCrossSchemaStepWithItsCaller()
    {
        TableSchema user = new("user", null, [new ColumnSchema("userId", "int", typeof(int), false, false, false, null, [])], ["userId"], []);
        TableSchema membership = new("membership", null, [.. new[] { "id", "userId", "profileId" }.Select(name => new ColumnSchema(name, "int", typeof(int), false, false, false, null, []))], ["id"], []);
        TableSchema profile = new("profile", null, [new ColumnSchema("profileId", "int", typeof(int), false, false, false, null, [])], ["profileId"], [], Schema: "shared");
        IReadOnlyList<IReadOnlyList<TableRelation>> paths = [[new("user", "membership", RelationCardinality.OneToMany, [["userId", "userId"]]), new("membership", "profile", RelationCardinality.ManyToOne, [["profileId", "profileId"]], TargetSchema: "shared")]];
        var files = new CodeGenerator(new ScaffoldingOptions("RelatedContext.Data", CustomRelations: paths)).CreateFiles(new DatabaseSchema("tenant_seed", [user, membership, profile]));
        const string PROBE = """
            using System;
            using System.Collections.Generic;
            using System.Data;
            using System.Threading;
            using System.Threading.Tasks;
            using RelatedContext.Data.Crudders;
            using RelatedContext.Data.Entities;
            using Xunit;
            using Zenze.Orm;
            using Zenze.Providers.MySql;
            using Zenze.Queries.Clauses;
            using Zenze.Queries.Modifiers;
            using Zenze.Queries.Sessions;
            using Zenze.Queries.Statements;
            using Zenze.Queries.Mapping;
            using Zenze.Tests.Support;

            public static class ContextProbe
            {
                public static async Task RunAsync()
                {
                    DataTable rows = new();
                    rows.Columns.Add("userId", typeof(int));
                    rows.Columns.Add("profileId", typeof(int));
                    rows.Rows.Add(1, 10);
                    TableDbSession recording = new(rows);
                    await using QuerySession session = new(recording, MySqlDialect.Instance);
                    List<SchemaResolutionContext> requests = [];
                    TableMapFactory tableMapFactory = new(session, "tenant_#", context =>
                    {
                        requests.Add(context);
                        return context.SchemaReference switch
                        {
                            "tenant_#" or "tenant_seed" => "tenant_456",
                            "shared" => "common_456",
                            _ => throw new InvalidOperationException("Unexpected schema reference")
                        };
                    });
                    CrudderFactory factory = new(session, tableMapFactory, []);
                    UserCrudder users = factory.Create<UserCrudder>();
                    var profiles = await users.GetRelatedProfileListByUserIdAsync(new User { UserId = 1 }, cancellationToken: CancellationToken.None);
                    Assert.Equal(10, Assert.Single(profiles).ProfileId);
                    Assert.Equal(2, requests.Count);
                    Assert.Null(requests[0].CallerTable);
                    Assert.Equal("shared", requests[1].SchemaReference);
                    Assert.Equal("membership", requests[1].CallerTable?.GetName());
                    Assert.Equal("tenant_456", requests[1].CallerTable?.GetSchema());
                    Assert.Equal("related1", requests[1].CallerTable?.GetAlias());
                    Assert.Same(session, requests[1].Session);
                    Assert.Contains("JOIN `common_456`.`profile` AS `related2`", recording.Sql[0]);
                    Assert.Contains("JOIN `tenant_456`.`membership` AS `related1`", recording.Sql[0]);

                    ProfileCrudder source = factory.Create<ProfileCrudder>();
                    requests.Clear();
                    var relatedUsers = await source.GetRelatedUserListByProfileIdAsync(new Profile { ProfileId = 10 });
                    Assert.Equal(1, Assert.Single(relatedUsers).UserId);
                    SchemaResolutionContext inverse = Assert.Single(requests);
                    Assert.Equal("tenant_seed", inverse.SchemaReference);
                    Assert.Same(source.Table, inverse.CallerTable);
                    Assert.Equal("common_456", inverse.CallerTable?.GetSchema());
                    Assert.Same(session, inverse.Session);
                    Assert.Contains("JOIN `tenant_456`.`user` AS `related2`", recording.Sql[1]);
                    Assert.Contains("JOIN `tenant_456`.`membership` AS `related1`", recording.Sql[1]);
                }
            }
            """;
        string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("RelatedContextModels", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(PROBE)), assemblies.Append(typeof(ICrudder<>).Assembly.Location).Append(typeof(RelatedSchemaContextTests).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)));
        MethodInfo method = Assembly.Load(stream.ToArray()).GetType("ContextProbe")?.GetMethod("RunAsync") ?? throw new InvalidOperationException();
        await (method.Invoke(null, null) as Task ?? throw new InvalidOperationException());
    }
}
