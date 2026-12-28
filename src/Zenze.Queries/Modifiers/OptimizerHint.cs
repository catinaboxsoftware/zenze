using System;
using System.Text.RegularExpressions;
using Zenze.Queries.Statements;

namespace Zenze.Queries.Modifiers;

/// <summary>
/// Represents an optimizer hint, written by the SQL dialect right after the statement keyword (MySQL: <c>SELECT /*+ NAME(arguments) */ ...</c>).
/// The hints of a database are created by its dialect package as static extension members
/// (e.g. <c>OptimizerHint.MaxExecutionTime(1000)</c>, <c>OptimizerHint.JoinOrder("o", "u")</c> in Zenze.Providers.MySql).
/// </summary>
public sealed partial class OptimizerHint
{
    /// <summary>
    /// Gives the arguments, read when the hint is written
    /// </summary>
    private readonly Func<string> _getArguments;

    /// <summary>
    /// Initializes an optimizer hint
    /// </summary>
    /// <param name="name">The hint name (letters, digits and underscores)</param>
    /// <param name="arguments">The arguments, written as-is between the parentheses (they cannot contain comment delimiters)</param>
    /// <param name="statementLevel">Whether the hint applies to the whole statement (e.g. MySQL MAX_EXECUTION_TIME) rather than to a query block, so it is kept on the outermost query (e.g. by <see cref="SelectQuery.CreateCountQuery"/>)</param>
    /// <exception cref="ArgumentException">Thrown when the name is not valid or the arguments contain a comment delimiter</exception>
    public OptimizerHint(string name, string arguments = "", bool statementLevel = false) : this(name, () => arguments, statementLevel) => CheckArguments(arguments);

    /// <summary>
    /// Initializes an optimizer hint whose arguments are written only when the query is built, e.g. from the names of mapped tables
    /// </summary>
    /// <param name="name">The hint name (letters, digits and underscores)</param>
    /// <param name="getArguments">Gives the arguments, written as-is between the parentheses (they cannot contain comment delimiters)</param>
    /// <param name="statementLevel">Whether the hint applies to the whole statement rather than to a query block</param>
    /// <exception cref="ArgumentException">Thrown when the name is not valid</exception>
    public OptimizerHint(string name, Func<string> getArguments, bool statementLevel = false)
    {
        if (!NameRegex().IsMatch(name)) throw new ArgumentException($"'{name}' is not a valid hint name", nameof(name));
        ArgumentNullException.ThrowIfNull(getArguments);
        Name = name;
        _getArguments = getArguments;
        StatementLevel = statementLevel;
    }

    /// <summary>
    /// Gets the hint name
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the arguments, written between the parentheses
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when the arguments contain a comment delimiter</exception>
    public string Arguments => CheckArguments(_getArguments());

    /// <summary>
    /// Gets whether the hint applies to the whole statement rather than to a query block
    /// </summary>
    public bool StatementLevel { get; }

    /// <summary>
    /// Gets the hint text: <c>NAME(arguments)</c>
    /// </summary>
    public override string ToString() => $"{Name}({Arguments})";

    /// <summary>
    /// Checks the arguments of a hint: a comment delimiter would close the comment of the hint and let arbitrary SQL be written
    /// </summary>
    /// <param name="arguments">The arguments</param>
    /// <returns>The arguments</returns>
    /// <exception cref="ArgumentException">Thrown when the arguments contain a comment delimiter</exception>
    private static string CheckArguments(string arguments) => arguments.Contains("*/") || arguments.Contains("/*") ? throw new ArgumentException("Hint arguments cannot contain comment delimiters", nameof(arguments)) : arguments;

    /// <summary>
    /// Matches a hint name: an identifier
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex NameRegex();
}
