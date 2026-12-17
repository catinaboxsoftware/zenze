using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Normalizes foreign keys and custom paths into the same validated relation representation and creates their inverses
/// </summary>
internal static class TableRelations
{
    /// <summary>
    /// Creates distinct validated paths and their inverse paths
    /// </summary>
    /// <param name="schema">The available table models</param>
    /// <param name="options">The naming, alias and relation options</param>
    /// <returns>The normalized paths with explicit logical schema names</returns>
    internal static IReadOnlyList<IReadOnlyList<TableRelation>> CreatePaths(DatabaseSchema schema, ScaffoldingOptions options)
    {
        //indicizzo i modelli per schema logico e converto le sole chiavi lette dal catalogo
        Dictionary<(string Schema, string Table), TableSchema> tables = schema.Tables.ToDictionary(table => (SchemaAliasMapping.GetGeneratedName(table.Schema ?? schema.Name, options.SchemaAliases), table.Name));
        List<IReadOnlyList<TableRelation>> declarations = [];
        foreach (TableSchema table in schema.Tables)
        {
            string sourceSchema = SchemaAliasMapping.GetGeneratedName(table.Schema ?? schema.Name, options.SchemaAliases);
            foreach (ForeignKeySchema key in table.ForeignKeys)
            {
                string targetSchema = SchemaAliasMapping.GetGeneratedName(key.ReferencedSchema ?? table.Schema ?? schema.Name, options.SchemaAliases);
                if (!tables.ContainsKey((targetSchema, key.ReferencedTable)))
                {
                    continue;
                }
                declarations.Add([new TableRelation(table.Name, key.ReferencedTable, RelationCardinality.ManyToOne, key.Columns.Select((column, index) => new[] { column, key.ReferencedColumns[index] }).ToArray(), sourceSchema, targetSchema)]);
            }
        }
        declarations.AddRange(options.CustomRelations ?? []);
        //valido le dichiarazioni custom nello spazio dei nomi generati, senza riapplicare gli alias
        HashSet<string> identities = [];
        List<IReadOnlyList<TableRelation>> paths = [];
        foreach (IReadOnlyList<TableRelation> declaration in declarations)
        {
            if (declaration == null || declaration.Count == 0)
            {
                throw new InvalidOperationException("A relation path must have at least one step");
            }
            List<TableRelation> normalized = [];
            string currentSchema = SchemaAliasMapping.GetGeneratedName(schema.Name, options.SchemaAliases);
            string? previousTable = null;
            foreach (TableRelation step in declaration)
            {
                if (step == null || !Enum.IsDefined(step.Cardinality) || string.IsNullOrWhiteSpace(step.SourceTable) || string.IsNullOrWhiteSpace(step.TargetTable))
                {
                    throw new InvalidOperationException("A relation step must specify its tables and a valid cardinality");
                }
                string sourceSchema = step.SourceSchema ?? currentSchema;
                string targetSchema = step.TargetSchema ?? sourceSchema;
                if (previousTable != null && (step.SourceTable != previousTable || sourceSchema != currentSchema))
                {
                    throw new InvalidOperationException($"The relation step {step.SourceTable} does not continue the preceding step");
                }
                if (!tables.TryGetValue((sourceSchema, step.SourceTable), out TableSchema? source) || !tables.TryGetValue((targetSchema, step.TargetTable), out TableSchema? target))
                {
                    throw new InvalidOperationException($"The relation {sourceSchema}.{step.SourceTable} -> {targetSchema}.{step.TargetTable} refers to a table without a scaffolded model");
                }
                if (source.IsView || target.IsView)
                {
                    throw new InvalidOperationException($"The relation {step.SourceTable} -> {step.TargetTable} refers to a view: join it with the reader of the view instead");
                }
                if (step.Columns == null || step.Columns.Count == 0)
                {
                    throw new InvalidOperationException("A relation step must specify at least one column pair");
                }
                foreach (string[] pair in step.Columns)
                {
                    if (pair == null || pair.Length != 2 || !source.Columns.Any(column => column.Name == pair[0]) || !target.Columns.Any(column => column.Name == pair[1]))
                    {
                        throw new InvalidOperationException($"Each column pair of {step.SourceTable} -> {step.TargetTable} must contain two existing column names");
                    }
                }
                normalized.Add(step with { SourceSchema = sourceSchema, TargetSchema = targetSchema });
                currentSchema = targetSchema;
                previousTable = step.TargetTable;
            }
            //inverto il percorso già normalizzato, conservando gli schemi di entrambi gli estremi
            IReadOnlyList<TableRelation> inverse = normalized.AsEnumerable().Reverse().Select(step => new TableRelation(step.TargetTable, step.SourceTable, step.Cardinality switch { RelationCardinality.OneToMany => RelationCardinality.ManyToOne, RelationCardinality.ManyToOne => RelationCardinality.OneToMany, _ => step.Cardinality }, step.Columns.Select(pair => new[] { pair[1], pair[0] }).ToArray(), step.TargetSchema, step.SourceSchema)).ToArray();
            foreach (IReadOnlyList<TableRelation> path in new[] { normalized, inverse })
            {
                if (identities.Add(JsonSerializer.Serialize(path)))
                {
                    paths.Add(path);
                }
            }
        }
        return paths;
    }
}
