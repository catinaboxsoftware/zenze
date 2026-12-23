using System.Collections.Generic;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Represents the schema of a database, as read by an <see cref="ISchemaReader"/>: the tables the code generator turns into entities, maps and crudders
/// </summary>
/// <param name="Name">The database (or schema) name</param>
/// <param name="Tables">The tables, ordered by name</param>
public sealed record DatabaseSchema(string Name, IReadOnlyList<TableSchema> Tables);
