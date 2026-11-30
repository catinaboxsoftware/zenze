using Zenze.Queries.Dialects;

namespace Zenze.Tests.Support;

/// <summary>
/// Standard dialect with a parameter limit small enough to make large inserts split into more commands in a test
/// </summary>
public sealed class SmallParameterLimitDialect : SqlDialectBase
{
    /// <inheritdoc />
    public override int MaxParameterCount => 9;

    /// <inheritdoc />
    protected override string QuoteIdentifier(string identifier) => $"\"{identifier}\"";
}
