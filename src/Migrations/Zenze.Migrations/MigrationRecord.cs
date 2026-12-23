using System;

namespace Zenze.Migrations;

/// <summary>
/// Represents a script applied to a database, as the history table keeps it
/// </summary>
/// <param name="Version">The number of the script</param>
/// <param name="Hash">The SHA-256 of the script when it was applied</param>
/// <param name="ExecutionDateTime">When it was applied, in UTC</param>
public sealed record MigrationRecord(uint Version, string Hash, DateTime ExecutionDateTime);
