using System.Collections.Generic;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Describes one equality-based step of a relation path supplied to the scaffolder or read from a foreign key
/// </summary>
/// <param name="SourceTable">The source table name</param>
/// <param name="TargetTable">The target table name</param>
/// <param name="Cardinality">The multiplicity in both directions</param>
/// <param name="Columns">The ordered pairs of source and target column names</param>
/// <param name="SourceSchema">The source schema or alias, or null for the current path schema</param>
/// <param name="TargetSchema">The target schema or alias, or null for the source schema</param>
public sealed record TableRelation(string SourceTable, string TargetTable, RelationCardinality Cardinality, IReadOnlyList<string[]> Columns, string? SourceSchema = null, string? TargetSchema = null);
