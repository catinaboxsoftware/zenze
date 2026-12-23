using System.Collections.Generic;

namespace Zenze.Ado;

/// <summary>
/// Represents the options of a command run from SQL text: its parameters and whether to prepare it on the server.
/// A dictionary of parameters converts to options by itself, so <c>ExecuteAsync(sql, parameters)</c> needs no <c>new</c>.
/// The options are properties and not constructor parameters, so that a new one can be added without changing the calls already written.
/// </summary>
public sealed record CommandOptions
{
    /// <summary>
    /// Gets the parameters, by name, or null for none
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Parameters { get; init; }

    /// <summary>
    /// Gets whether to prepare the command on the server before running it, or null for the choice of the session (<see cref="IDbSession.PrepareCommands"/>)
    /// </summary>
    public bool? Prepare { get; init; }

    /// <summary>
    /// Creates the options of a command with these parameters and the choice of the session on the preparation
    /// </summary>
    /// <param name="parameters">The parameters, by name</param>
    public static implicit operator CommandOptions(Dictionary<string, object?> parameters) => new() { Parameters = parameters };
}
