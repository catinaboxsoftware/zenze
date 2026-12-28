using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Expressions;

/// <summary>
/// Represents a function call: <c>NAME([DISTINCT] arg1, arg2, ...)</c>
/// </summary>
public partial class FunctionExpression : IUntypedExpression
{
    /// <summary>
    /// Initializes a function call
    /// </summary>
    /// <param name="name">The function name (letters, digits, underscores, optionally qualified with dots)</param>
    /// <param name="arguments">The arguments</param>
    /// <param name="distinct">Whether to write DISTINCT before the arguments (e.g. COUNT(DISTINCT x))</param>
    /// <exception cref="ArgumentException">Thrown when the name is not a valid function name</exception>
    public FunctionExpression(string name, IReadOnlyList<ISqlExpression> arguments, bool distinct = false)
    {
        //accetto solo identificatori, perché scrivo il nome così com'è e non voglio aprire la porta a SQL arbitrario
        if (!FunctionNameRegex().IsMatch(name)) throw new ArgumentException($"'{name}' is not a valid function name", nameof(name));
        Name = name;
        Arguments = arguments;
        Distinct = distinct;
    }

    /// <summary>
    /// Gets the function name
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the arguments
    /// </summary>
    public IReadOnlyList<ISqlExpression> Arguments { get; }

    /// <summary>
    /// Gets whether DISTINCT is written before the arguments
    /// </summary>
    public bool Distinct { get; }

    /// <inheritdoc />
    /// <remarks>The dialect can write the function in its own syntax (<see cref="Dialects.SqlDialectBase.AppendFunction"/>);
    /// otherwise it is written as <c>NAME([DISTINCT] arg1, arg2, ...)</c></remarks>
    void IQueryStub.AppendQueryStub(QueryBuildContext ctx)
    {
        if (!ctx.Dialect.AppendFunction(ctx, this)) AppendCall(ctx, Name, Arguments, Distinct);
    }

    /// <summary>
    /// Writes a function call in the standard form <c>NAME([DISTINCT] arg1, arg2, ...)</c>.
    /// Dialects can use it to write a function under a different name (e.g. LENGTH as CHAR_LENGTH).
    /// </summary>
    /// <param name="ctx">The build context</param>
    /// <param name="name">The function name, written as-is</param>
    /// <param name="arguments">The arguments</param>
    /// <param name="distinct">Whether to write DISTINCT before the arguments</param>
    public static void AppendCall(QueryBuildContext ctx, string name, IReadOnlyList<ISqlExpression> arguments, bool distinct = false)
    {
        ctx.Sql.Append(name).Append('(');
        if (distinct) ctx.Sql.Append("DISTINCT ");
        for (int i = 0; i < arguments.Count; i++)
        {
            if (i > 0) ctx.Sql.Append(", ");
            arguments[i].AppendQueryStub(ctx);
        }
        ctx.Sql.Append(')');
    }

    /// <summary>
    /// Matches a function name: identifiers, optionally qualified with dots
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$")]
    private static partial Regex FunctionNameRegex();
}
