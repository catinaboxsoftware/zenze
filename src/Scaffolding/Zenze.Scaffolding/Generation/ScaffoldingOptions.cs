using System.Collections.Generic;
using Zenze.Scaffolding.Schema;

namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Represents the options of the code generator
/// </summary>
/// <param name="Namespace">The root namespace of the generated code; entities, table maps, crudders and enumerations go in its <c>Entities</c>, <c>TableMaps</c>, <c>Crudders</c> and <c>Enums</c> namespaces</param>
/// <param name="Singularize">Whether the entity names are the English singular of the table names (e.g. <c>users</c> becomes <c>User</c>); by default they are the table names in PascalCase</param>
/// <param name="EntitySuffix">The suffix of the entity names, <c>Entity</c> by default, added as <paramref name="EntitySuffixPolicy"/> says</param>
/// <param name="EntityNames">Entity names chosen by hand, by table name, used instead of the computed ones (e.g. for tables named in Italian with <paramref name="Singularize"/>)</param>
/// <param name="EntitySuffixPolicy">Which entity names get the suffix: only the clashing ones (default) or every computed one</param>
/// <param name="Mode">What is generated: everything the ORM needs (default), or only the table maps and the enumerations for the query builder</param>
/// <param name="CustomRelations">The additional ordered relation paths, or null for none</param>
/// <param name="SchemaAliases">The exact physical-to-generated schema mappings, or null for none</param>
public sealed record ScaffoldingOptions(string Namespace, bool Singularize = false, string EntitySuffix = "Entity", IReadOnlyDictionary<string, string>? EntityNames = null, EntitySuffixPolicy EntitySuffixPolicy = EntitySuffixPolicy.Auto, ScaffoldMode Mode = ScaffoldMode.Orm, IReadOnlyList<IReadOnlyList<TableRelation>>? CustomRelations = null, IReadOnlyDictionary<string, string>? SchemaAliases = null);
