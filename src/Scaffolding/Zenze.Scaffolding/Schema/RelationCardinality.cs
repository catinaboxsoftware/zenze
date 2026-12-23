namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Describes the multiplicity of a relation in both directions
/// </summary>
public enum RelationCardinality
{
    /// <summary>
    /// Relates at most one row in either direction
    /// </summary>
    OneToOne,

    /// <summary>
    /// Relates many target rows to one source row
    /// </summary>
    OneToMany,

    /// <summary>
    /// Relates one target row to many source rows
    /// </summary>
    ManyToOne,

    /// <summary>
    /// Relates many rows in either direction
    /// </summary>
    ManyToMany
}
