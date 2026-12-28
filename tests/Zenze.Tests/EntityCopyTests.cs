using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects entity value copying and the separation between new and hydrated change tracking
/// </summary>
public sealed class EntityCopyTests
{
    /// <summary>
    /// Copies every mapped value, including keys and generated columns, while retaining the destination's original values
    /// </summary>
    [Fact]
    public void CopyToCopiesAllColumnsThroughTheDestinationSetters()
    {
        FixtureEntity source = new() { Id = 42, Name = "source", Notes = "notes", Status = FixtureEnums.Status.Published, CreatedAt = new DateTime(2026, 1, 1), UpdatedAt = new DateTime(2026, 2, 1) };
        PropertyInfo generated = typeof(FixtureEntity).GetProperty(nameof(FixtureEntity.NameLength)) ?? throw new InvalidOperationException();
        generated.SetValue(source, 6);
        FixtureEntity target = new();
        target.Hydrate(new FixtureEntity { Id = 7, Name = "stored" });
        target.Name = "pending";

        EntityBase<FixtureEntity> entity = source;
        entity.CopyTo(target, includePrimaryKey: true);

        Assert.Equal((source.Id, source.Name, source.Notes, source.Status, source.CreatedAt, source.UpdatedAt, source.NameLength), (target.Id, target.Name, target.Notes, target.Status, target.CreatedAt, target.UpdatedAt, target.NameLength));
        IReadOnlyList<ColumnChange> changes = GetChanges(target);
        Assert.Equal(new[] { "id", "name", "notes", "created_at", "status", "updated_at" }, changes.Select(change => change.Column.Name));
        Assert.Equal("stored", changes.Single(change => change.Column.Name == "name").OldValue);
        Assert.Equal("source", source.Name);
    }

    /// <summary>
    /// Preserves the destination primary key and its tracking state when keys are not explicitly included
    /// </summary>
    [Fact]
    public void CopyToPreservesDestinationKeysByDefault()
    {
        FixtureTableMap table = new();
        FixtureEntity source = new() { Id = 42, Name = "source" };
        FixtureEntity target = new();
        target.Hydrate(new FixtureEntity { Id = 7, Name = "stored" });
        EntityBase<FixtureEntity> entity = source;
        entity.CopyTo(target);
        Assert.Equal((7, "source"), (target.Id, target.Name));
        Assert.False(target.IsColumnChanged(table.Id));
        Assert.Null(target.GetOriginalValue(table.Id));
        Assert.Equal("stored", target.GetOriginalValue(table.Name));
        target.Id = 8;
        entity.CopyTo(target);
        Assert.Equal(8, target.Id);
        Assert.True(target.IsColumnChanged(table.Id));
        Assert.Equal(7, target.GetOriginalValue(table.Id));
        entity.CopyTo(target, includePrimaryKey: true);
        Assert.Equal(42, target.Id);
        Assert.Equal(7, target.GetOriginalValue(table.Id));
    }

    /// <summary>
    /// Creates a distinct entity with optional primary keys and fresh tracking instead of copying persistence state
    /// </summary>
    [Fact]
    public void CloneCreatesANewEntityWithValuesAndFreshTracking()
    {
        FixtureEntity source = new();
        source.Hydrate(new FixtureEntity { Id = 42, Name = "stored", Notes = "notes" });
        source.Name = "changed";

        FixtureEntity clone = source.Clone();

        Assert.NotSame(source, clone);
        Assert.Equal((0, source.Name, source.Notes), (clone.Id, clone.Name, clone.Notes));
        IReadOnlyList<ColumnChange> changes = GetChanges(clone);
        Assert.Equal(5, changes.Count);
        Assert.All(changes, change => Assert.Null(change.OldValue));
        clone.Name = "clone";
        Assert.Equal("changed", source.Name);
        Assert.Equal("stored", Assert.Single(GetChanges(source)).OldValue);
        Assert.Null(GetChanges(clone).Single(change => change.Column.Name == "name").OldValue);
        FixtureEntity withKey = source.Clone(includePrimaryKey: true);
        Assert.Equal(source.Id, withKey.Id);
        Assert.Contains(GetChanges(withKey), change => change.Column.Name == "id");
    }

    /// <summary>
    /// Resets pending changes after hydration and tracks subsequent edits against the hydrated values
    /// </summary>
    [Fact]
    public void HydrateResetsChangesAndEstablishesStoredValues()
    {
        FixtureEntity source = new() { Id = 42, Name = "stored", Status = FixtureEnums.Status.Published };
        FixtureEntity target = new() { Name = "pending" };

        EntityBase<FixtureEntity> entity = target;
        entity.Hydrate(source);

        Assert.Equal((source.Id, source.Name, source.Status), (target.Id, target.Name, target.Status));
        Assert.Empty(GetChanges(target));
        Assert.NotEmpty(GetChanges(source));
        target.Name = "changed";
        ColumnChange change = Assert.Single(GetChanges(target));
        Assert.Equal(("name", "stored", "changed"), (change.Column.Name, change.OldValue, change.NewValue));
        target.Hydrate(target);
        Assert.Empty(GetChanges(target));
        Assert.Equal("changed", target.Name);
        target.Name = "next";
        Assert.Equal("changed", Assert.Single(GetChanges(target)).OldValue);
    }

    /// <summary>
    /// Reads the changes observed by the crudder without using a database
    /// </summary>
    /// <param name="entity">The entity to inspect</param>
    /// <returns>The pending column changes</returns>
    private static IReadOnlyList<ColumnChange> GetChanges(FixtureEntity entity)
    {
        FixtureCrudder crudder = new CrudderFactory(new QuerySession(new RecordingDbSession(), MySqlDialect.Instance)).Create<FixtureCrudder>();
        MethodInfo method = typeof(FixtureCrudder).BaseType?.GetMethod("GetColumnChanges", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new InvalidOperationException();
        return method.Invoke(crudder, [entity]) as IReadOnlyList<ColumnChange> ?? throw new InvalidOperationException();
    }
}
