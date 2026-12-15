using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Orm;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;

namespace Zenze.Tests;

/// <summary>
/// Protects custom path validation, JSON contracts, inverse cardinality and schema alias normalization
/// </summary>
public sealed class TableRelationTests
{
    /// <summary>
    /// Creates forward and inverse methods from ordered custom paths while retaining automatic foreign key methods
    /// </summary>
    [Fact]
    public void GeneratesCustomPathsAndTheirInversesAlongsideForeignKeys()
    {
        DatabaseSchema schema = CreateSchema();
        IReadOnlyList<IReadOnlyList<TableRelation>> paths = [[new("user", "userProfile", RelationCardinality.OneToMany, [["userId", "userId"]]), new("userProfile", "profile", RelationCardinality.ManyToOne, [["profileId", "profileId"]])]];
        var files = new CodeGenerator(new ScaffoldingOptions("App.Data", CustomRelations: paths, SchemaAliases: new Dictionary<string, string> { ["tenant_123"] = "tenant_#" })).CreateFiles(schema);
        string users = files.Single(file => file.RelativePath == "Crudders/Generated/UserCrudder.g.cs").Content;
        string profiles = files.Single(file => file.RelativePath == "Crudders/Generated/ProfileCrudder.g.cs").Content;
        Assert.Contains("GetRelatedProfileListByUserIdAsync(User entity, Func<ProfileTableMap, PredicateCollection>? where = null, Func<ProfileTableMap, IReadOnlyList<(ISqlExpression Column, SortDirection Direction)>>? orderBy = null, long? limit = null, CancellationToken cancellationToken", users);
        Assert.Contains("relatedQuery.InnerJoin(relatedTable2, join2);", users);
        Assert.DoesNotContain("AddExists", users);
        Assert.DoesNotContain("SelectDistinct", users);
        Assert.Contains("GetRelatedUserListByProfileIdAsync", profiles);
        Assert.Contains("GetRelatedUserProfileListByUserIdAsync", users);
        Assert.Contains("DefaultSchema => \"tenant_#\"", files.Single(file => file.RelativePath == "TableMaps/UserTableMap.g.cs").Content);
    }

    /// <summary>
    /// Rejects empty, disconnected, unknown and malformed relation paths before emitting code
    /// </summary>
    [Fact]
    public void RejectsInvalidPaths()
    {
        DatabaseSchema schema = CreateSchema();
        IReadOnlyList<TableRelation>[] invalid =
        [
            [],
            [new("user", "missing", RelationCardinality.OneToMany, [["userId", "id"]])],
            [new("user", "userProfile", RelationCardinality.OneToMany, [["userId"]])],
            [new("user", "userProfile", RelationCardinality.OneToMany, [["missing", "userId"]])],
            [new("user", "userProfile", RelationCardinality.OneToMany, [])],
            [new("user", "userProfile", (RelationCardinality)99, [["userId", "userId"]])],
            [new("user", "userProfile", RelationCardinality.OneToMany, [["userId", "userId"]]), new("user", "profile", RelationCardinality.OneToMany, [["userId", "profileId"]])]
        ];
        foreach (IReadOnlyList<TableRelation> path in invalid)
        {
            Assert.Throws<InvalidOperationException>(() => new CodeGenerator(new ScaffoldingOptions("App.Data", CustomRelations: [path])).CreateFiles(schema));
        }
    }

    /// <summary>
    /// Reads only the documented nested-array JSON contract with explicit string cardinality
    /// </summary>
    [Fact]
    public async Task ReadsStrictRelationJson()
    {
        string path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, """[[{"sourceTable":"user","targetTable":"profile","cardinality":"ManyToMany","columns":[["userId","profileId"]]}]]""");
            var paths = await TableRelationMapping.ReadAsync(path);
            Assert.Equal(RelationCardinality.ManyToMany, Assert.Single(Assert.Single(paths)).Cardinality);
            foreach (string json in new[] { "null", "[[]]", "[[null]]", """[[{"sourceTable":"user","targetTable":"profile","columns":[]}]]""", """[[{"sourceTable":"user","targetTable":"profile","cardinality":0,"columns":[]}]]""", """[[{"sourceTable":"user","targetTable":"profile","cardinality":"ManyToMany","columns":[],"typo":true}]]""" })
            {
                await File.WriteAllTextAsync(path, json);
                await Assert.ThrowsAsync<JsonException>(() => TableRelationMapping.ReadAsync(path));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Maps aliases once and trusts numeric foreign keys already validated by the database
    /// </summary>
    [Fact]
    public void MapsAliasesOnceAndKeepsCompatibleForeignKeys()
    {
        DatabaseSchema schema = CreateSchema();
        schema = schema with { Tables = schema.Tables.Select(table => table.Name == "userProfile" ? table with { Columns = table.Columns.Select(column => column.Name == "userId" ? column with { ClrType = typeof(short), DatabaseType = "smallint" } : column).ToArray() } : table).ToArray() };
        Dictionary<string, string> aliases = new() { ["tenant_123"] = "middle", ["middle"] = "final" };
        var files = new CodeGenerator(new ScaffoldingOptions("App.Data", SchemaAliases: aliases)).CreateFiles(schema);
        Assert.Contains("DefaultSchema => \"middle\"", files.Single(file => file.RelativePath == "TableMaps/UserTableMap.g.cs").Content);
        Assert.Contains("GetRelatedUserByUserIdAsync", files.Single(file => file.RelativePath == "Crudders/Generated/UserProfileCrudder.g.cs").Content);
        Assert.Equal("middle", SchemaAliasMapping.GetGeneratedName("tenant_123", aliases));
        Assert.Equal("tenant_123", SchemaAliasMapping.GetPhysicalName("middle", aliases));
    }

    /// <summary>
    /// Compiles the custom relation examples in both languages of the scaffold documentation against the models described by their JSON
    /// </summary>
    [Fact]
    public async Task CustomRelationDocsExamplesCompile()
    {
        DirectoryInfo? directory = new(Directory.GetCurrentDirectory());
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "README.md")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        string path = Path.GetTempFileName();
        try
        {
            foreach ((string fileName, string heading) in new[] { ("docs/en/scaffold.md", "## Custom relations"), ("docs/it/scaffold.md", "## Relazioni custom") })
            {
                string markdown = await File.ReadAllTextAsync(Path.Combine(directory.FullName, fileName));
                int start = markdown.IndexOf(heading, StringComparison.Ordinal);
                int end = markdown.IndexOf(fileName == "docs/en/scaffold.md" ? "## Only the query builder" : "## Solo il query builder", start, StringComparison.Ordinal);
                string section = markdown[start..end];
                string json = Regex.Match(section, @"```json\n([\s\S]*?)\n```").Groups[1].Value;
                await File.WriteAllTextAsync(path, json);
                var paths = await TableRelationMapping.ReadAsync(path);
                var files = new CodeGenerator(new ScaffoldingOptions("App.Data", CustomRelations: paths)).CreateFiles(CreateSchema());
                var trees = files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Concat(Regex.Matches(section, @"```csharp\n([\s\S]*?)\n```").Select(match => CSharpSyntaxTree.ParseText(match.Groups[1].Value)));
                string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
                CSharpCompilation compilation = CSharpCompilation.Create("ReadmeRelations", trees, assemblies.Append(typeof(ICrudder<>).Assembly.Location).Distinct().Select(assembly => MetadataReference.CreateFromFile(assembly)), new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable));
                Diagnostic[] errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning).ToArray();
                Assert.True(errors.Length == 0, string.Join("\n", errors.Select(error => error.ToString())));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Creates three table models with direct foreign keys and an association carrying an additional column
    /// </summary>
    /// <returns>The test models</returns>
    private static DatabaseSchema CreateSchema()
    {
        ColumnSchema userId = new("userId", "int", typeof(int), false, false, false, null, []);
        ColumnSchema profileId = new("profileId", "int", typeof(int), false, false, false, null, []);
        return new DatabaseSchema("tenant_123", [new("user", null, [userId], ["userId"], []), new("profile", null, [profileId], ["profileId"], []), new("userProfile", null, [userId, profileId, new("role", "text", typeof(string), false, false, false, null, [])], ["userId", "profileId"], [new("user", ["userId"], "user", ["userId"]), new("profile", ["profileId"], "profile", ["profileId"])])]);
    }
}
