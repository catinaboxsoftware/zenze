using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Cli;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Statements;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;

namespace Zenze.Tests;

/// <summary>
/// Protects atomic PostgreSQL type schema identifiers in generated table maps
/// </summary>
public sealed class TypeSchemaMappingTests
{
    /// <summary>
    /// Constructs generated maps and resolves dotted type schema aliases before quoting them as single identifiers
    /// </summary>
    [Fact]
    public void GeneratedMapsPreserveAtomicTypeSchemaNames()
    {
        DatabaseSchema schema = new("public", [new TableSchema("item", null, [new ColumnSchema("id", "integer", typeof(int), false, false, false, null, []), new ColumnSchema("state", "enum", typeof(string), false, false, false, null, [], DbTypeName: "\"State\"", DbTypeOwnerSchema: "shared.types"), new ColumnSchema("other_state", "enum", typeof(string), false, false, false, null, [], DbTypeName: "\"State\"", DbTypeOwnerSchema: "shared.types")], ["id"], [])]);
        ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "postgresql", "--output", "Data", "--namespace", "TypeSchema.Data", "--schema-alias", "shared.types=logical.types"], "Host=unused");
        var files = new CodeGenerator(new ScaffoldingOptions(arguments.Namespace, SchemaAliases: arguments.SchemaAliases)).CreateFiles(schema);
        string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("TypeSchemaModels", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)), assemblies.Append(typeof(ICrudder<>).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        var emitted = compilation.Emit(stream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        Type type = Assembly.Load(stream.ToArray()).GetType("TypeSchema.Data.TableMaps.ItemTableMap") ?? throw new InvalidOperationException();
        foreach (string owner in new[] { "shared.types", "shared.\"types", "shared\\types" })
        {
            List<string> references = [];
            Func<SchemaResolutionContext, string> resolveSchema = context =>
            {
                references.Add(context.SchemaReference);
                return context.SchemaReference == "logical.types" ? owner : context.SchemaReference;
            };
            TableMapFactory factory = new(resolveSchema: resolveSchema);
            MethodInfo create = typeof(TableMapFactory).GetMethods().Single(method => method.Name == "Create" && method.IsPublic && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual([typeof(string), typeof(string)])).MakeGenericMethod(type);
            TableMapBase map = create.Invoke(factory, ["t", "tenant"]) as TableMapBase ?? throw new InvalidOperationException();
            ColumnMap<string> state = map.GetColumns().OfType<ColumnMap<string>>().Single(column => column.Name == "state");
            ISqlExpression expression = state.GetDbValue("ready") as ISqlExpression ?? throw new InvalidOperationException();
            SelectQuery selectQuery = new SelectQuery().Select(expression);
            Assert.Equal("SELECT CAST(@p0 AS \"" + owner.Replace("\"", "\"\"") + "\".\"State\")", selectQuery.GetQuery(PostgreSqlDialect.Instance).query);
            Assert.Equal("SELECT @p0", selectQuery.GetQuery(MySqlDialect.Instance).query);
            Assert.Equal(new[] { "tenant", "logical.types" }, references);
        }
        Assert.Throws<ArgumentException>(() => TableMapNames.ResolveSchema("shared.types", null));
    }

    /// <summary>
    /// Rejects empty and control-bearing type schemas while preserving the stricter table schema validation
    /// </summary>
    [Fact]
    public void ValidatesResolvedTypeSchemasWithoutSplittingIdentifiers()
    {
        Assert.Equal("shared.types", TableMapNames.ResolveTypeSchema("shared.types", null));
        Assert.Equal("shared.types", TableMapNames.ResolveTypeSchema("logical", _ => "shared.types"));
        Assert.Throws<ArgumentException>(() => TableMapNames.ResolveTypeSchema("", null));
        Assert.Throws<ArgumentException>(() => TableMapNames.ResolveTypeSchema("logical", _ => " "));
        Assert.Throws<ArgumentException>(() => TableMapNames.ResolveTypeSchema("logical", _ => "shared\0types"));
        Assert.Throws<ArgumentException>(() => TableMapNames.ResolveSchema("logical", _ => "shared.types"));
    }
}
