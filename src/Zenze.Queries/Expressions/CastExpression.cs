using System;
using System.Text.RegularExpressions;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a type conversion: <c>CAST(expression AS type)</c>
/// </summary>
public partial class CastExpression : IUntypedExpression
{
    /// <summary>
    /// Initializes a type conversion
    /// </summary>
    /// <param name="expression">The expression to convert</param>
    /// <param name="typeName">The target type, as the database names it (e.g. "DECIMAL(10, 2)", "CHAR(20)", "UNSIGNED INTEGER", or in PostgreSQL "jsonb", "status[]", "audit.\"OrderStatus\"")</param>
    /// <exception cref="ArgumentException">Thrown when the type name is not valid</exception>
    public CastExpression(ISqlExpression expression, string typeName)
    {
        //accetto solo nomi, anche tra virgolette o con lo schema, seguiti al più da (n) o (n, m) e da [], perché scrivo il tipo così com'è
        if (!TypeNameRegex().IsMatch(typeName)) throw new ArgumentException($"'{typeName}' is not a valid type name", nameof(typeName));
        Expression = expression;
        TypeName = typeName;
    }

    /// <summary>
    /// Gets the expression to convert
    /// </summary>
    public ISqlExpression Expression { get; }

    /// <summary>
    /// Gets the target type
    /// </summary>
    public string TypeName { get; }

    /// <inheritdoc />
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        ctx.Sql.Append("CAST(");
        Expression.AppendQueryStub(ctx);
        ctx.Sql.Append(" AS ").Append(TypeName).Append(')');
    }

    /// <summary>
    /// Matches a type name: a name (a word or a quoted identifier without backslashes and control characters, which some databases read as escapes, optionally after a schema) and more words, optionally followed by (n) or (n, m), and by [] for arrays
    /// </summary>
    [GeneratedRegex(@"^([A-Za-z_][A-Za-z0-9_]*|""([^""\\\p{Cc}]|"""")+"")(\.([A-Za-z_][A-Za-z0-9_]*|""([^""\\\p{Cc}]|"""")+""))?( [A-Za-z_][A-Za-z0-9_]*)*( ?\(\s*\d+\s*(,\s*\d+\s*)?\))?(\[\])*$")]
    private static partial Regex TypeNameRegex();
}
