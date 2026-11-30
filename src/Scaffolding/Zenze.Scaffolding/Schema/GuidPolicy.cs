using System;

namespace Zenze.Scaffolding.Schema;

/// <summary>
/// Which columns of MySQL, MariaDB and SQLite are read as <see cref="Guid"/>: a <c>char(36)</c> or <c>binary(16)</c> column may hold GUIDs or other values,
/// the MariaDB <c>uuid</c> type (and on SQLite the declared types <c>UUID</c>, <c>GUID</c> and <c>UNIQUEIDENTIFIER</c>) always holds GUIDs.
/// On PostgreSQL <c>uuid</c> is always a GUID, since Npgsql cannot read nor compare it as text.
/// </summary>
public enum GuidPolicy
{
    /// <summary>
    /// Every column that can hold a GUID is a GUID: <c>uuid</c>, <c>char(36)</c> and <c>binary(16)</c> (on SQLite not <c>binary(16)</c>, since the driver writes GUIDs as text)
    /// </summary>
    Auto,

    /// <summary>
    /// The <c>uuid</c> columns are GUIDs; a <c>char(36)</c> or <c>binary(16)</c> column is a GUID only when listed among the GUID columns
    /// </summary>
    Manual,

    /// <summary>
    /// No column is a GUID: <c>uuid</c> and <c>char(36)</c> are text, <c>binary(16)</c> is bytes (MySQL, MariaDB and SQLite only)
    /// </summary>
    Never
}
