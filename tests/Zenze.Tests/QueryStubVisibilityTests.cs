using System.Linq;
using System.Reflection;
using Xunit;
using Zenze.Providers.MySql;
using Zenze.Queries.Statements;

namespace Zenze.Tests;

/// <summary>
/// Protects the fluent API from a method that is not part of it: the writing of a query part into the build context belongs to <see cref="IQueryStub"/>,
/// and stays out of the public methods of the types that implement it.
/// </summary>
public sealed class QueryStubVisibilityTests
{
    /// <summary>
    /// Checks that no public type of the query builder and of the MySQL provider has a public method that writes the stub: it is implemented explicitly.
    /// </summary>
    [Fact]
    public void NoPublicTypeShowsTheMethodThatWritesTheStub()
    {
        Assembly[] assemblies = [typeof(SelectQuery).Assembly, typeof(GroupConcatExpression).Assembly];
        string[] exposed = [.. assemblies.SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type != typeof(IQueryStub) && !type.IsInterface)
            .Where(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Any(method => method.Name == "AppendQueryStub"))
            .Select(type => type.FullName ?? type.Name)];
        Assert.Empty(exposed);
    }
}
