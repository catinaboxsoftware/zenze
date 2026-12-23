using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;
using Zenze.Cli;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;

namespace Zenze.Tests;

/// <summary>
/// Protects the reading of the command line of the scaffolder: options with values, repeatable options, the connection string from the environment and the errors.
/// </summary>
public sealed class ScaffoldArgumentsTests
{
    /// <summary>
    /// Checks that every option is read; repeatable options collect their values; the option wins over the environment connection string.
    /// </summary>
    [Fact]
    public void ReadsTheOptions()
    {
        ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--connection", "Server=db", "--output", "Data", "--namespace", "Shop.Data", "--provider", "Postgres", "--guid", "users.code", "--guid", "orders.code", "--singularize", "--entity-suffix", "Row", "--entity-suffix-policy", "all", "--entity-name", "utenti=Utente", "--exclude-table", "_migration", "--exclude-table", "audit", "--exclude-column", "stores.position", "--exclude-column", "dbo.sites.area"], "Server=env");

        Assert.Equal(("Server=db", "Data", "Shop.Data", "postgresql", true, "Row", EntitySuffixPolicy.All, GuidPolicy.Manual), (arguments.ConnectionString, arguments.OutputDirectory, arguments.Namespace, arguments.Provider, arguments.Singularize, arguments.EntitySuffix, arguments.EntitySuffixPolicy, arguments.GuidPolicy));
        Assert.Equal(new[] { "users.code", "orders.code" }, arguments.GuidColumns);
        Assert.Equal("Utente", arguments.EntityNames["utenti"]);
        Assert.Equal(new[] { "_migration", "audit" }, arguments.ExcludedTables);
        Assert.Equal(new[] { "stores.position", "dbo.sites.area" }, arguments.ExcludedColumns);

        //senza opzioni prendo la connessione dell'ambiente, la policy manuale dei GUID e il suffisso Entity solo sui nomi in conflitto
        ScaffoldArguments defaults = ScaffoldArguments.Parse(["scaffold", "--provider", "mariadb", "--output", "Data", "--namespace", "Shop.Data", "--guid-policy", "auto"], "Server=env");
        Assert.Equal(("Server=env", "mysql", GuidPolicy.Auto, "Entity", EntitySuffixPolicy.Auto, ScaffoldMode.Orm), (defaults.ConnectionString, defaults.Provider, defaults.GuidPolicy, defaults.EntitySuffix, defaults.EntitySuffixPolicy, defaults.Mode));
        Assert.Empty(defaults.ExcludedTables ?? []);
        Assert.Equal(ScaffoldMode.Query, ScaffoldArguments.Parse(["scaffold", "--provider", "sqlite", "--output", "Data", "--namespace", "Shop.Data", "--mode", "Query"], "Data Source=a.db").Mode);
    }

    /// <summary>
    /// Reads exact schema aliases and the custom relations JSON path using the repeatable option conventions
    /// </summary>
    [Fact]
    public void ReadsSchemaAliasesAndCustomRelations()
    {
        ScaffoldArguments arguments = ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "App.Data", "--schema-alias", "tenant_123=old", "--schema-alias", "tenant_123=tenant_#", "--schema-alias", "shared=common", "--custom-relations", "customRelations.json", "--guid", "shared.profile.id"], "Server=unused");
        Assert.Equal("customRelations.json", arguments.CustomRelationsFile);
        Assert.Equal(new[] { "shared.profile.id" }, arguments.GuidColumns);
        Assert.NotNull(arguments.SchemaAliases);
        Assert.Equal("tenant_#", arguments.SchemaAliases["tenant_123"]);
        Assert.Equal("common", arguments.SchemaAliases["shared"]);
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "postgresql", "--output", "Data", "--namespace", "App.Data", "--schema-alias", "shared=invalid\0schema"], "Host=unused"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "App.Data", "--schema-alias", "invalid"], "Server=unused"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "App.Data", "--schema-alias", "tenant="], "Server=unused"));
    }

    /// <summary>
    /// Checks that a wrong command, an unknown option, a missing value, a malformed value, a missing required option (also --provider) or an incompatible GUID option are refused.
    /// </summary>
    [Fact]
    public void RefusesWrongArguments()
    {
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["generate", "--output", "Data", "--namespace", "N"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--tables", "x"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "--namespace", "N"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--guid", "code"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N"], null));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--output", "Data", "--namespace", "N", "--provider", "oracle"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--output", "Data", "--namespace", "N"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--guid-policy", "auto", "--guid", "t.c"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "postgresql", "--output", "Data", "--namespace", "N", "--guid-policy", "never"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--guid-policy", "some"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--entity-suffix-policy", "some"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--entity-suffix", "-x"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--entity-suffix", ""], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--namespace", "N"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--mode", "entities"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "Shop.1Data"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--entity-name", "a=1bad"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--exclude-table"], "Server=env"));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse(["scaffold", "--provider", "mysql", "--output", "Data", "--namespace", "N", "--exclude-column", "position"], "Server=env"));
    }

    /// <summary>
    /// Checks that the concurrency columns are read with or without table and schema, the check needs no value, and a name with empty or too many parts is refused.
    /// </summary>
    [Fact]
    public void ReadsTheConcurrencyColumnsAndTheCheck()
    {
        string[] required = ["scaffold", "--provider", "sqlite", "--connection", "c", "--output", "o", "--namespace", "N"];
        ScaffoldArguments arguments = ScaffoldArguments.Parse([.. required, "--concurrency-column", "version", "--check", "--concurrency-column", "s.t.c"], null);
        Assert.True(arguments.IsCheck);
        Assert.Equal(new[] { "version", "s.t.c" }, arguments.ConcurrencyColumns);
        Assert.False(ScaffoldArguments.Parse(required, null).IsCheck);
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse([.. required, "--concurrency-column", "t..c"], null));
        Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse([.. required, "--concurrency-column", "a.b.c.d"], null));
    }

    /// <summary>
    /// Checks that the views and the JSON columns are read with their type, also generic, and what is not the name of a type or of a column is refused.
    /// </summary>
    [Fact]
    public void ReadsTheViewsAndTheJsonColumns()
    {
        string[] required = ["scaffold", "--provider", "sqlite", "--connection", "c", "--output", "o", "--namespace", "N"];
        ScaffoldArguments arguments = ScaffoldArguments.Parse([.. required, "--view", "a", "--view", "*", "--json-column", "t.c=System.Collections.Generic.Dictionary<string, Shop.Tag[]>", "--json-column", "s.t.d=Shop.Tag[]"], null);
        Assert.Equal(new[] { "a", "*" }, arguments.Views);
        Assert.Equal("System.Collections.Generic.Dictionary<string, Shop.Tag[]>", arguments.JsonColumns?["t.c"]);
        foreach (string wrong in new[] { "t.c", "c=Shop.Tag", "t.c=", "t.c=Shop.Tag?", "t.c=Shop.Tag>(null); evil(", "t.c=Shop Tag", "t.c=System.Collections.Generic.List<>", "t.c=Shop.Tag//x", "t..c=Shop.Tag" })
        {
            Assert.Throws<ArgumentException>(() => ScaffoldArguments.Parse([.. required, "--json-column", wrong], null));
        }
    }

    /// <summary>
    /// Checks that the guide command writes the guide for the AI assistants embedded in the tool.
    /// </summary>
    [Fact]
    public async Task WritesTheGuide()
    {
        StringWriter output = new();
        Assert.Equal(0, await GuideCommand.RunAsync(output));
        Assert.StartsWith("# Zenze", output.ToString());
    }
}
