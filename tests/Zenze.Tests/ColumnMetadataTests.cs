using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Orm;
using Zenze.Queries.Mapping;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;
using Zenze.TestFixtures;

namespace Zenze.Tests;

/// <summary>
/// Protects column metadata and the common CRUD rules derived from database value effects
/// </summary>
public sealed class ColumnMetadataTests
{
    /// <summary>
    /// Separates calculated columns, incremental numbers, defaults and automatic updates
    /// </summary>
    [Fact]
    public void DescribesIndependentDatabaseColumnEffects()
    {
        FixtureTableMap table = new();
        ColumnMapBase plain = new ColumnMap<int>(table, "plain");
        Assert.False(plain.IsPrimaryKey || plain.IsGenerated || plain.IsAutoIncrement || plain.IsSetOnInsert || plain.IsUpdatedOnUpdate);
        ColumnMapBase identity = new ColumnMap<int>(table, "identity", isPrimaryKey: true, isAutoIncrement: true);
        Assert.True(identity.IsPrimaryKey && identity.IsAutoIncrement && identity.IsSetOnInsert);
        Assert.False(identity.IsGenerated || identity.IsUpdatedOnUpdate);
        ColumnMapBase calculated = new ColumnMap<int>(table, "calculated", isGenerated: true);
        Assert.True(calculated.IsGenerated && calculated.IsSetOnInsert && calculated.IsUpdatedOnUpdate);
        Assert.False(calculated.IsPrimaryKey || calculated.IsAutoIncrement);
        ColumnMapBase timestamp = new ColumnMap<DateTime>(table, "timestamp", isSetOnInsert: true, isUpdatedOnUpdate: true);
        Assert.True(timestamp.IsSetOnInsert && timestamp.IsUpdatedOnUpdate);
        Assert.False(timestamp.IsGenerated || timestamp.IsAutoIncrement);
    }

    /// <summary>
    /// Filters writes before conversions and reads database defaults and automatic update values from generated maps
    /// </summary>
    [Fact]
    public async Task AppliesMetadataRulesThroughTheCommonCrudder()
    {
        ColumnSchema id = new("id", "int", typeof(int), false, false, false, null, []);
        ColumnSchema name = new("name", "text", typeof(string), false, false, false, null, []);
        DatabaseSchema schema = new("shop", [
            new TableSchema("plain", null, [id, name, new ColumnSchema("status", "enum", typeof(string), false, false, false, null, ["ready", "done"])], ["id"], []),
            new TableSchema("defaults", null, [id, new ColumnSchema("stamp", "timestamp", typeof(DateTime), false, false, false, null, [], IsSetOnInsert: true)], ["id"], []),
            new TableSchema("touch", null, [id, name, new ColumnSchema("stamp", "timestamp", typeof(DateTime), false, false, false, null, [], IsSetOnInsert: true, IsUpdatedOnUpdate: true)], ["id"], [])]);
        var files = new CodeGenerator(new ScaffoldingOptions("Metadata.Data")).CreateFiles(schema);
        Assert.DoesNotContain("GetInsertValues", string.Concat(files.Select(file => file.Content)));
        Assert.DoesNotContain("IsReadAfterUpdate", string.Concat(files.Select(file => file.Content)));
        const string PROBE = """
            using System;
            using System.Data;
            using System.Threading.Tasks;
            using Metadata.Data.Crudders;
            using Metadata.Data.Entities;
            using Metadata.Data.Enums;
            using Xunit;
            using Zenze.Orm;
            using Zenze.Providers.MySql;
            using Zenze.Queries.Clauses;
            using Zenze.Queries.Modifiers;
            using Zenze.Queries.Sessions;
            using Zenze.Queries.Statements;
            using Zenze.Tests.Support;

            public static class MetadataChecks
            {
                public static async Task RunAsync()
                {
                    RecordingDbSession recording = new();
                    await using QuerySession session = new(recording, MySqlDialect.Instance);
                    PlainCrudder plain = new CrudderFactory(session).Create<PlainCrudder>();
                    Assert.True(plain.Table.Id.IsPrimaryKey);
                    Assert.False(plain.Table.Status.IsPrimaryKey);
                    Assert.Equal(1, await plain.InsertAsync(new Plain { Id = 1, Name = "complete", Status = PlainEnums.Status.Ready }));
                    Assert.Single(recording.Sql);
                    recording.Sql.Clear();
                    Plain entity = new() { Id = 7, Name = "before", Status = (PlainEnums.Status)999 };
                    entity.SetColumnChange(plain.Table.Status, false);
                    Assert.Equal(1, await plain.InsertAsync(entity));
                    Assert.Equal(2, recording.Sql.Count);
                    Assert.DoesNotContain("status", recording.Sql[0]);
                    entity.Id = 8;
                    entity.Name = "after";
                    Assert.Equal(1, await plain.UpdateAsync(entity));
                    Assert.Equal(3, recording.Sql.Count);
                    Assert.Contains("SET `name` =", recording.Sql[2]);
                    Assert.DoesNotContain("SET `id`", recording.Sql[2]);
                    Assert.DoesNotContain("status", recording.Sql[2]);

                    DateTime expected = new(2026, 12, 1, 10, 0, 0);
                    DataTable defaultsRows = new();
                    defaultsRows.Columns.Add("id", typeof(int));
                    defaultsRows.Columns.Add("stamp", typeof(DateTime));
                    defaultsRows.Rows.Add(9, expected);
                    TableDbSession defaultsRecording = new(defaultsRows);
                    await using QuerySession defaultsSession = new(defaultsRecording, MySqlDialect.Instance);
                    DefaultsCrudder defaults = new CrudderFactory(defaultsSession).Create<DefaultsCrudder>();
                    Assert.True(defaults.Table.Stamp.IsSetOnInsert);
                    Assert.False(defaults.Table.Stamp.IsGenerated || defaults.Table.Stamp.IsUpdatedOnUpdate);
                    Defaults withDefault = new() { Id = 9 };
                    Assert.Equal(1, await defaults.InsertAsync(withDefault));
                    Assert.Equal(expected, withDefault.Stamp);
                    Assert.Equal(2, defaultsRecording.Sql.Count);
                    Assert.DoesNotContain("stamp", defaultsRecording.Sql[0]);

                    DataTable updatedRows = new();
                    updatedRows.Columns.Add("id", typeof(int));
                    updatedRows.Columns.Add("name", typeof(string));
                    updatedRows.Columns.Add("stamp", typeof(DateTime));
                    updatedRows.Rows.Add(10, "changed", expected);
                    TableDbSession updatesRecording = new(updatedRows);
                    await using QuerySession updatesSession = new(updatesRecording, MySqlDialect.Instance);
                    TouchCrudder touch = new CrudderFactory(updatesSession).Create<TouchCrudder>();
                    Assert.True(touch.Table.Stamp.IsUpdatedOnUpdate);
                    Touch updated = new();
                    updated.Hydrate(new Touch { Id = 10, Name = "stored", Stamp = expected.AddDays(-1) });
                    updated.Name = "changed";
                    Assert.Equal(1, await touch.UpdateAsync(updated));
                    Assert.Equal(expected, updated.Stamp);
                    Assert.Equal(2, updatesRecording.Sql.Count);
                    Assert.DoesNotContain("stamp", updatesRecording.Sql[0]);
                }
            }
            """;
        string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("ColumnMetadataModels", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(PROBE)), assemblies.Append(typeof(ICrudder<>).Assembly.Location).Append(typeof(ColumnMetadataTests).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        var emitted = compilation.Emit(stream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)));
        MethodInfo method = Assembly.Load(stream.ToArray()).GetType("MetadataChecks")?.GetMethod("RunAsync") ?? throw new InvalidOperationException();
        await (method.Invoke(null, null) as Task ?? throw new InvalidOperationException());
    }
}
