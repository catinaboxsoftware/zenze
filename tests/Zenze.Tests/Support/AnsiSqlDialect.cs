using Zenze.Queries.Dialects;

namespace Zenze.Tests.Support;

/// <summary>
/// Implements the standard ANSI SQL dialect used by the tests: identifiers in double quotes, the standard forms of every clause.
/// </summary>
public sealed class AnsiSqlDialect : SqlDialectBase
{
    /// <summary>
    /// Gets a shared instance of the dialect
    /// </summary>
    public static AnsiSqlDialect Instance { get; } = new();

    /// <inheritdoc />
    protected override string QuoteIdentifier(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";
}
