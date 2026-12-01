using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using Zenze.Orm;
using Zenze.Queries.Mapping;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects shared entity tracking, including writes across multiple bitmap words
/// </summary>
public sealed class EntityBaseTests
{
    /// <summary>
    /// Tracks assignments of equal values and retains the first original value through later writes and forced changes
    /// </summary>
    [Fact]
    public void RetainsOriginalValuesAcrossRepeatedAndEqualAssignments()
    {
        FixtureEntity entity = new();
        FixtureTableMap table = new("alias", "archive");
        entity.Name = "";
        Assert.True(entity.IsColumnChanged(table.Name));
        Assert.Null(entity.GetOriginalValue(table.Name));
        entity.Hydrate(entity);
        entity.Name = "";
        entity.Name = "second";
        entity.Name = "third";
        Assert.Equal("", entity.GetOriginalValue(table.Name));
        entity.MarkAllColumnsChanged();
        entity.Name = "fourth";
        Assert.Equal("", entity.GetOriginalValue(table.Name));
        entity.Hydrate(entity);
        entity.Name = "last";
        Assert.Equal("fourth", entity.GetOriginalValue(table.Name));
        Assert.Same(typeof(EntityBase<FixtureEntity>), typeof(FixtureEntity).GetMethod(nameof(FixtureEntity.Clone))?.DeclaringType);
    }

    /// <summary>
    /// Exposes copying, cloning, hydration and explicit tracking acceptance through the common entity interface
    /// </summary>
    [Fact]
    public void SupportsCommonOperationsThroughTheEntityInterface()
    {
        FixtureTableMap table = new();
        FixtureEntity source = new() { Id = 42, Name = "stored" };
        IEntity<FixtureEntity> entity = source;
        Assert.True(entity.IsColumnChanged(table.Name));
        entity.ClearChangedColumns();
        Assert.False(entity.IsColumnChanged(table.Name));
        Assert.Null(entity.GetOriginalValue(table.Name));
        source.Name = "changed";
        Assert.Equal("stored", entity.GetOriginalValue(table.Name));
        entity.MarkAllColumnsChanged();
        Assert.True(entity.IsColumnChanged(table.Id));
        Assert.Equal("stored", entity.GetOriginalValue(table.Name));
        FixtureEntity clone = entity.Clone();
        Assert.NotSame(source, clone);
        Assert.Equal(source.Name, clone.Name);
        Assert.True(clone.IsColumnChanged(table.Name));
        FixtureEntity target = new();
        entity.CopyTo(target);
        Assert.Equal((0, "changed"), (target.Id, target.Name));
        Assert.False(target.IsColumnChanged(table.Id));
        entity.CopyTo(target, includePrimaryKey: true);
        Assert.Equal(42, target.Id);
        entity.Hydrate(target);
        Assert.False(entity.IsColumnChanged(table.Name));
        source.Name = "accepted";
        entity.ClearChangedColumns();
        Assert.Equal("accepted", source.Name);
        Assert.Null(entity.GetOriginalValue(table.Name));
        source.Name = "next";
        Assert.Equal("accepted", entity.GetOriginalValue(table.Name));
    }

    /// <summary>
    /// Toggles one mapped column through the interface without changing values, other flags or existing originals
    /// </summary>
    [Fact]
    public void SupportsManualColumnChangeFlags()
    {
        FixtureTableMap table = new("manual", "archive");
        FixtureEntity row = new();
        row.Hydrate(new FixtureEntity { Name = "stored", Notes = "original notes" });
        IEntity<FixtureEntity> entity = row;
        row.Name = "changed";
        row.Notes = "changed notes";
        entity.SetColumnChange(table.Name, false);
        Assert.False(entity.IsColumnChanged(table.Name));
        Assert.Null(entity.GetOriginalValue(table.Name));
        Assert.Equal("changed", row.Name);
        Assert.True(entity.IsColumnChanged(table.Notes));
        Assert.Equal("original notes", entity.GetOriginalValue(table.Notes));
        entity.SetColumnChange(table.Notes, true);
        Assert.Equal("original notes", entity.GetOriginalValue(table.Notes));
        entity.SetColumnChange(table.Name, true);
        Assert.True(entity.IsColumnChanged(table.Name));
        Assert.Null(entity.GetOriginalValue(table.Name));
        entity.SetColumnChange(table.Name, false);
        row.Name = "next";
        Assert.Equal("changed", entity.GetOriginalValue(table.Name));
        FixtureEntity fresh = new();
        fresh.SetColumnChange(table.Name, true);
        fresh.SetColumnChange(table.Name, false);
        fresh.Name = "new";
        Assert.Null(fresh.GetOriginalValue(table.Name));
    }

    /// <summary>
    /// Rejects foreign tables and unknown columns even when no original values have been allocated
    /// </summary>
    [Fact]
    public void RejectsMapsOutsideTheEntityMetadata()
    {
        FixtureEntity entity = new();
        FixtureTableMap table = new();
        ColumnMap<int> unknown = new(table, "missing");
        ColumnMap<int> foreign = new(new NoKeyTableMap(null, null), "id");
        Assert.Throws<ArgumentException>(() => entity.SetColumnChange(unknown, true));
        Assert.Throws<ArgumentException>(() => entity.SetColumnChange(foreign, false));
        Assert.Throws<ArgumentException>(() => entity.IsColumnChanged(unknown));
        Assert.Throws<ArgumentException>(() => entity.GetOriginalValue(unknown));
        Assert.Throws<ArgumentException>(() => entity.IsColumnChanged(foreign));
        Assert.Throws<ArgumentException>(() => entity.GetOriginalValue(foreign));
    }

    /// <summary>
    /// Preserves originals, resets every bitmap word and copies generated values when an entity has more than 128 columns
    /// </summary>
    [Fact]
    public void TracksGeneratedEntitiesAcrossBitmapBoundaries()
    {
        DatabaseSchema schema = new("shop", [new TableSchema("wide", null, [.. Enumerable.Range(0, 131).Select(index => new ColumnSchema("c" + index, "int", typeof(int), false, false, index == 130, null, []))], ["c0", "c64", "c128"], [])]);
        var files = new CodeGenerator(new ScaffoldingOptions("WideEntity.Data")).CreateFiles(schema);
        const string probe = """
            using System;
            using WideEntity.Data.Entities;
            using WideEntity.Data.TableMaps;
            using Xunit;
            using Zenze.Queries.Mapping;

            public static class WideEntityChecks
            {
                public static void Run()
                {
                    WideTableMap table = new("mapped", "archive");
                    Wide entity = new();
                    IColumnMap[] columns = [table.C0, table.C63, table.C64, table.C127, table.C128, table.C129];
                    Action<Wide, int>[] setters = [(row, value) => row.C0 = value, (row, value) => row.C63 = value, (row, value) => row.C64 = value, (row, value) => row.C127 = value, (row, value) => row.C128 = value, (row, value) => row.C129 = value];
                    foreach (IColumnMap column in ((ITableMap)table).Columns)
                    {
                        Assert.False(entity.IsColumnChanged(column));
                        entity.SetColumnChange(column, false);
                        entity.SetColumnChange(column, true);
                        Assert.True(entity.IsColumnChanged(column));
                        Assert.Null(entity.GetOriginalValue(column));
                        entity.SetColumnChange(column, false);
                        Assert.False(entity.IsColumnChanged(column));
                    }
                    for (int index = 0; index < columns.Length; index++)
                    {
                        setters[index](entity, index + 1);
                        Assert.True(entity.IsColumnChanged(columns[index]));
                        Assert.Null(entity.GetOriginalValue(columns[index]));
                    }
                    entity.C130 = 99;
                    entity.Hydrate(entity);
                    for (int index = 0; index < columns.Length; index++)
                    {
                        Assert.False(entity.IsColumnChanged(columns[index]));
                        setters[index](entity, index + 10);
                        setters[index](entity, index + 20);
                        Assert.Equal(index + 1, entity.GetOriginalValue(columns[index]));
                    }
                    Wide clone = entity.Clone();
                    Assert.NotSame(entity, clone);
                    Assert.Equal(99, clone.C130);
                    Assert.Equal((0, 0, 0), (clone.C0, clone.C64, clone.C128));
                    Wide withKeys = entity.Clone(includePrimaryKey: true);
                    Assert.Equal((entity.C0, entity.C64, entity.C128), (withKeys.C0, withKeys.C64, withKeys.C128));
                    Assert.Equal(entity.C129, clone.C129);
                    foreach (IColumnMap column in columns)
                    {
                        Assert.Equal(column.Name is not ("c0" or "c64" or "c128"), clone.IsColumnChanged(column));
                        Assert.Null(clone.GetOriginalValue(column));
                    }
                    Assert.False(clone.IsColumnChanged(table.C130));
                    entity.MarkAllColumnsChanged();
                    foreach (IColumnMap column in ((ITableMap)table).Columns)
                    {
                        Assert.True(entity.IsColumnChanged(column));
                    }
                    entity.Hydrate(clone);
                    foreach (IColumnMap column in ((ITableMap)table).Columns)
                    {
                        Assert.False(entity.IsColumnChanged(column));
                        Assert.Null(entity.GetOriginalValue(column));
                    }
                    entity.MarkAllColumnsChanged();
                    entity.ClearChangedColumns();
                    foreach (IColumnMap column in ((ITableMap)table).Columns)
                    {
                        Assert.False(entity.IsColumnChanged(column));
                    }
                    entity.C128 = 777;
                    Assert.Equal(clone.C128, entity.GetOriginalValue(table.C128));
                    Assert.False(entity.IsColumnChanged(table.C0));
                }
            }
            """;
        string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        CSharpCompilation compilation = CSharpCompilation.Create("WideEntityRegression", files.Select(file => CSharpSyntaxTree.ParseText(file.Content)).Append(CSharpSyntaxTree.ParseText(probe)), assemblies.Append(typeof(EntityBase<>).Assembly.Location).Append(typeof(EntityBaseTests).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        var emitted = compilation.Emit(stream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)));
        MethodInfo method = Assembly.Load(stream.ToArray()).GetType("WideEntityChecks")?.GetMethod("Run") ?? throw new InvalidOperationException();
        method.Invoke(null, null);
    }
}
