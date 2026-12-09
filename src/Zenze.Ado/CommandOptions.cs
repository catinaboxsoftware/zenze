using System.Collections.Generic;

namespace Zenze.Ado;

/// <summary>
/// The options of a command run from SQL text: its parameters and whether to prepare it on the server.
/// A dictionary of parameters converts to options by itself, so <c>ExecuteAsync(sql, parameters)</c> needs no <c>new</c>.
/// </summary>
/// <param name="Parameters">The parameters, by name, or null for none</param>
/// <param name="Prepare">Whether to prepare the command on the server before running it, or null for the choice of the session (<see cref="IDbSession.PrepareCommands"/>)</param>
public sealed record CommandOptions(IReadOnlyDictionary<string, object?>? Parameters = null, bool? Prepare = null)
{
    /// <summary>
    /// Creates the options of a command with these parameters and the choice of the session on the preparation
    /// </summary>
    /// <param name="parameters">The parameters, by name</param>
    //nomino il parametro: senza nome il compilatore sceglie il costruttore di copia del record, tramite questa stessa conversione, e la ricorsione non finisce
    public static implicit operator CommandOptions(Dictionary<string, object?> parameters) => new(Parameters: parameters);
}
