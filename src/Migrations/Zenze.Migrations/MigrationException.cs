using System;

namespace Zenze.Migrations;

/// <summary>
/// Represents a migration that cannot run: two scripts with the same number, a script applied that is missing or changed, the lock held by another instance beyond the timeout
/// </summary>
/// <param name="message">The message</param>
public sealed class MigrationException(string message) : Exception(message);
