using System;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Tells which columns of MySQL, MariaDB and SQLite are read as <see cref="Guid"/>: a <c>char(36)</c> or <c>binary(16)</c> column may hold GUIDs or other values,
/// the MariaDB <c>uuid</c> type (and on SQLite the declared types <c>UUID</c>, <c>GUID</c> and <c>UNIQUEIDENTIFIER</c>) always holds GUIDs.
/// On PostgreSQL <c>uuid</c> is always a GUID, since Npgsql cannot read nor compare it as text.
/// </summary>
public enum GuidPolicy
{
    /// <summary>
    /// Treats every column that can hold a GUID as a GUID: <c>uuid</c>, <c>char(36)</c> and <c>binary(16)</c> (on SQLite not <c>binary(16)</c>, since the driver writes GUIDs as text)
    /// </summary>
    Auto,

    /// <summary>
    /// Treats the <c>uuid</c> columns as GUIDs; a <c>char(36)</c> or <c>binary(16)</c> column is a GUID only when listed among the GUID columns
    /// </summary>
    Manual,

    /// <summary>
    /// Treats no column as a GUID: <c>uuid</c> and <c>char(36)</c> are text, <c>binary(16)</c> is bytes (MySQL, MariaDB and SQLite only)
    /// </summary>
    Never
}
