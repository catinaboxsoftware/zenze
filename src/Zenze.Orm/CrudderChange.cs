using System.Collections.Generic;
using Zenze.Queries.Mapping;

namespace Zenze.Orm;

/// <summary>
/// A write made by a crudder on the row of an entity, given to the <see cref="ICrudderHook"/> after the write
/// </summary>
/// <param name="Action">The write</param>
/// <param name="Table">The table of the row</param>
/// <param name="Entity">The entity, with the values read back after an insert or an update (e.g. the generated key)</param>
/// <param name="PrimaryKey">The values of the primary key as written to the database, in key order (an enumeration is its stored text, and on PostgreSQL a value that needs a cast is a cast expression); empty for a table without primary key</param>
/// <param name="Changes">The columns written with their old and new values: the columns set for an insert, the changed columns for an update, none for a delete; the old value is null for an entity not read from the database (e.g. built by hand)</param>
public sealed record CrudderChange(CrudderAction Action, ITableMap Table, object Entity, IReadOnlyList<object?> PrimaryKey, IReadOnlyList<ColumnChange> Changes);
