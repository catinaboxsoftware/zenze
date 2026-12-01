using System;
using Xunit;
using Zenze.Scaffolding.Schema;

namespace Zenze.Tests;

/// <summary>
/// Protects GUID overrides when models are imported from different physical schemas
/// </summary>
public sealed class SchemaGuidTests
{
    /// <summary>
    /// Keeps physical schemas with different casing distinct while preserving relative column names
    /// </summary>
    [Fact]
    public void KeepsCaseDistinctSchemasSeparate()
    {
        string[] columns = ["shared.profile.id", "Shared.profile.token"];
        Assert.Equal(new[] { "profile.id" }, SchemaComposer.GetGuidColumns(columns, "shared"));
        Assert.Equal(new[] { "profile.token" }, SchemaComposer.GetGuidColumns(columns, "Shared"));
        Assert.Empty(SchemaComposer.GetGuidColumns(columns, "SHARED"));
    }

    /// <summary>
    /// Selects qualified GUID overrides only for their owning schema and retains relative overrides for the supplied reader
    /// </summary>
    [Fact]
    public void SelectsGuidOverridesForTheirPhysicalSchema()
    {
        string[] columns = ["orders.id", "shared.profile.id", "tenant_123.users.id"];
        Assert.Equal(new[] { "orders.id", "users.id" }, SchemaComposer.GetGuidColumns(columns, "tenant_123"));
        Assert.Equal(new[] { "orders.id", "profile.id" }, SchemaComposer.GetGuidColumns(columns, "shared"));
        Assert.Equal(new[] { "profile.id" }, SchemaComposer.GetGuidColumns(["shared.profile.id"], "shared"));
        Assert.Empty(SchemaComposer.GetGuidColumns(["shared.profile.id"], "other"));
        Assert.Throws<ArgumentException>(() => SchemaComposer.GetGuidColumns(["id"], "shared"));
        Assert.Throws<ArgumentException>(() => SchemaComposer.GetGuidColumns(["shared..id"], "shared"));
    }
}
