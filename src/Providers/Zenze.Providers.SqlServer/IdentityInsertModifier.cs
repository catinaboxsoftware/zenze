using Zenze.Queries.Modifiers;

namespace Zenze.Providers.SqlServer;

/// <summary>
/// Lets an INSERT write the value of an identity column, which SQL Server otherwise refuses: the statement runs with <c>SET IDENTITY_INSERT</c> on for its table
/// (e.g. <c>new InsertQuery().Into(users).Value(users.Id, 42).AddModifier(IdentityInsertModifier.Instance)</c>). For an entity use <c>InsertIdentityAsync</c> of Zenze.Orm.SqlServer
/// </summary>
public sealed class IdentityInsertModifier : IQueryModifier
{
    /// <summary>
    /// Creates the only instance
    /// </summary>
    private IdentityInsertModifier()
    {
    }

    /// <summary>
    /// Gets the modifier
    /// </summary>
    public static IdentityInsertModifier Instance { get; } = new();
}
