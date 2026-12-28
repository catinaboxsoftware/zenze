using System.Collections.Generic;

namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents what an INSERT does when a row conflicts with an existing one on a unique key:
/// update the given columns with the new values (upsert), or keep the existing row when no column is given
/// </summary>
/// <param name="KeyColumns">The columns of the unique key that detects the conflict; required by standard SQL to update, ignored by MySQL</param>
/// <param name="UpdateColumns">The columns updated with the new values; empty to keep the existing row</param>
public sealed record InsertConflict(IReadOnlyList<string> KeyColumns, IReadOnlyList<string> UpdateColumns);
