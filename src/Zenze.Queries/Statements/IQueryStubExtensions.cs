namespace Zenze.Queries.Statements;

/// <summary>
/// Lets the parts of a query write other parts through their <see cref="IQueryStub"/> contract also when they hold them by their own type:
/// the stubs implement <see cref="IQueryStub.AppendQueryStub"/> explicitly, so that it does not show among the methods of the fluent API
/// </summary>
internal static class IQueryStubExtensions
{
    /// <summary>
    /// Writes a stub into the build context
    /// </summary>
    /// <param name="stub">The stub, a part of a query</param>
    /// <param name="ctx">The build context</param>
    public static void AppendTo(this IQueryStub stub, QueryBuildContext ctx) => stub.AppendQueryStub(ctx);
}
