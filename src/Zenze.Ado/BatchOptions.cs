namespace Zenze.Ado;

/// <summary>
/// Represents the options of a batch: the parameters stay on each command, here go the choices of the whole batch.
/// The options are properties and not constructor parameters, so that a new one can be added without changing the calls already written.
/// </summary>
public sealed record BatchOptions
{
    /// <summary>
    /// Gets whether to prepare the batch on the server before running it, or null for the choice of the session (<see cref="IDbSession.PrepareCommands"/>)
    /// </summary>
    public bool? Prepare { get; init; }
}
