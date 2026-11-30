using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using Zenze.Orm;
using Zenze.Providers.MySql;
using Zenze.Queries;
using Zenze.Scaffolding.Generation;
using Zenze.Scaffolding.Schema;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the rule that every table needs a primary key: the generator refuses the tables without one, naming all of them, and the crudder refuses a map without one.
/// </summary>
public sealed class PrimaryKeyRequirementTests
{
    /// <summary>
    /// The generator refuses a schema with tables without a primary key, in both modes, and names all of them; a schema where every table has one is accepted.
    /// </summary>
    [Fact]
    public void GeneratorRefusesTablesWithoutAPrimaryKey()
    {
        ColumnSchema column = new("id", "int", typeof(int), false, false, false, null, []);
        DatabaseSchema schema = new("shop", [new TableSchema("orders", null, [column], ["id"], []), new TableSchema("audit_log", null, [column], [], []), new TableSchema("legacy", null, [column], [], [])]);
        foreach (ScaffoldMode mode in new[] { ScaffoldMode.Orm, ScaffoldMode.Query })
        {
            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new CodeGenerator(new ScaffoldingOptions("Shop.Data", Mode: mode)).CreateFiles(schema));
            Assert.Contains("audit_log, legacy", exception.Message);
            Assert.DoesNotContain("orders", exception.Message);
        }

        DatabaseSchema valid = new("shop", [new TableSchema("orders", null, [column], ["id"], [])]);
        Assert.NotEmpty(new CodeGenerator(new ScaffoldingOptions("Shop.Data")).CreateFiles(valid));
    }

    /// <summary>
    /// A crudder created on a map without a primary key is refused with the name of the table.
    /// </summary>
    [Fact]
    public async Task CrudderRefusesAMapWithoutAPrimaryKey()
    {
        await using QuerySession session = new(new RecordingDbSession(), MySqlDialect.Instance);
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new CrudderFactory(session, (IReadOnlyList<ICrudderHook>?)null).Create<NoKeyCrudder>());
        Assert.Contains("no_key", exception.Message);
    }
}
