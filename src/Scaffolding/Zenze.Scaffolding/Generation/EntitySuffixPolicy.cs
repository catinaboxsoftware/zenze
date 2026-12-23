namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Tells which entity names get the entity suffix
/// </summary>
public enum EntitySuffixPolicy
{
    /// <summary>
    /// Adds the suffix only to the names that would clash with a .NET type used by the generated code or with a part of the namespace (e.g. <c>Task</c> becomes <c>TaskEntity</c>)
    /// </summary>
    Auto,

    /// <summary>
    /// Adds the suffix to every entity name computed from its table (e.g. <c>users</c> becomes <c>UsersEntity</c>); the names chosen by hand stay as they are, unless they clash
    /// </summary>
    All
}
