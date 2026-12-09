namespace Zenze.Ado;

/// <summary>
/// The options of a batch: the parameters stay on each command, here go the choices of the whole batch
/// </summary>
/// <param name="Prepare">Whether to prepare the batch on the server before running it, or null for the choice of the session (<see cref="IDbSession.PrepareCommands"/>)</param>
public sealed record BatchOptions(bool? Prepare = null);
