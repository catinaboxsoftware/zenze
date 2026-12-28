using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Orm;
using Zenze.Queries.Sessions;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;

namespace Zenze.IntegrationTests;

/// <summary>
/// Exercises metadata-driven writes without database-generated values on real providers
/// </summary>
public static class ColumnMetadataScenario
{
    /// <summary>
    /// Verifies batch command counts, hooks, state acceptance and composite key order without row rereads
    /// </summary>
    /// <param name="session">The real provider session</param>
    /// <param name="reader">The catalog reader restricted to the scenario table when supported</param>
    /// <returns>The completion task</returns>
    public static async Task RunAsync(QuerySession session, ISchemaReader reader)
    {
        await session.ExecuteAsync("DROP TABLE IF EXISTS effect_plain");
        await session.ExecuteAsync("CREATE TABLE effect_plain (id INT NOT NULL, shard INT NOT NULL, name VARCHAR(30) NOT NULL, PRIMARY KEY (shard, id))");
        try
        {
            DatabaseSchema schema = await reader.GetSchemaAsync(session);
            schema = schema with { Tables = [schema.Tables.Single(table => table.Name == "effect_plain")] };
            Assert.All(schema.Tables[0].Columns, column => Assert.False(column.IsSetOnInsert || column.IsAutoIncrement || column.IsGenerated || column.IsUpdatedOnUpdate));
            var files = new CodeGenerator(new ScaffoldingOptions("WriteEffects.Data")).CreateFiles(schema);
            const string PROBE = """
                using System.Collections.Generic;
                using System.Threading.Tasks;
                using WriteEffects.Data.Crudders;
                using WriteEffects.Data.Entities;
                using Xunit;
                using Zenze.Orm;
                using Zenze.Queries.Clauses;
                using Zenze.Queries.Modifiers;
                using Zenze.Queries.Sessions;
                using Zenze.Queries.Statements;
                using Zenze.Queries.Mapping;

                public static class EffectWrites
                {
                    public static async Task RunAsync(QuerySession session, ICrudderHook hook)
                    {
                        EffectPlainCrudder crudder = new CrudderFactory(session, hooks: [hook]).Create<EffectPlainCrudder>();
                        EffectPlain first = new() { Id = 1, Shard = 10, Name = "one" };
                        Assert.Equal(1, await crudder.InsertAsync(first));
                        Assert.False(first.IsColumnChanged(crudder.Table.Name));
                        List<EffectPlain> rows = [new() { Id = 2, Shard = 10, Name = "two" }, new() { Id = 3, Shard = 10, Name = "three" }];
                        Assert.Equal(2, await crudder.InsertManyAsync(rows));
                        foreach (EffectPlain row in rows)
                        {
                            foreach (ColumnMapBase column in crudder.Table.GetColumns())
                            {
                                Assert.False(row.IsColumnChanged(column));
                            }
                        }
                        first.Name = "edited";
                        Assert.Equal(1, await crudder.UpdateAsync(first));
                        Assert.Equal("edited", (await crudder.SelectByPrimaryKeyAsync(10, 1))?.Name);
                    }
                }
                """;
            string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
            CSharpCompilation compilation = CSharpCompilation.Create("Effects" + Guid.NewGuid().ToString("N"), files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(PROBE)), assemblies.Append(typeof(ICrudder<>).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            using MemoryStream stream = new();
            var emitted = compilation.Emit(stream);
            Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)));
            MethodInfo method = Assembly.Load(stream.ToArray()).GetType("EffectWrites")?.GetMethod("RunAsync") ?? throw new InvalidOperationException();
            RecordingHook hook = new();
            await (method.Invoke(null, [session, hook]) as Task ?? throw new InvalidOperationException());
            Assert.Equal(4, hook.Changes.Count);
            Assert.All(hook.Changes.Take(3), change => Assert.Equal(CrudderAction.Insert, change.Action));
            Assert.Equal(new object?[] { 10, 1 }, hook.Changes[0].PrimaryKey);
            Assert.Equal(CrudderAction.Update, hook.Changes[3].Action);
            Assert.Equal(("one", "edited"), (Assert.Single(hook.Changes[3].Changes).OldValue, hook.Changes[3].Changes[0].NewValue));
            Assert.Equal(3L, await session.GetScalarAsync<long>("SELECT COUNT(*) FROM effect_plain"));
        }
        finally
        {
            await session.ExecuteAsync("DROP TABLE effect_plain");
        }
    }
}
