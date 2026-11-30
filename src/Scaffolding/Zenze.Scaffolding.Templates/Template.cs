using System;

namespace Zenze.Scaffolding.Templates;

/// <summary>
/// Template of the entity of a table: one property for each column, and a tracker of the columns set since the entity was created, read or written,
/// so that inserts write only the columns set (the others take the default of the database) and updates only the columns changed.
/// The code generator copies this class for every table, replacing the name <c>Template</c> with the name of the table and the members with the columns, as described by the <c>template</c> tags.
/// </summary>
/// <template>Class name: the table name in PascalCase. Summary: the table comment, if any.</template>
public sealed partial class Template
{
    /// <summary>
    /// The columns set since the entity was created, read or written, one bit for each column in the order of the table
    /// </summary>
    /// <template>One field for every 64 columns: _changedColumns up to 64 columns, otherwise _changedColumns0, _changedColumns1 and so on.</template>
    private ulong _changedColumns;

    /// <summary>
    /// The values of the columns before their first change since the entity was created, read or written, by position; null until a column changes
    /// </summary>
    private object?[]? _originalValues;

    /// <summary>
    /// Whether the values match a row read or written: only then the setters keep the original values, which a new entity does not have
    /// </summary>
    private bool _isStored;

    /// <summary>
    /// Auto-increment primary key
    /// </summary>
    /// <template>One property for each column: name in PascalCase, .NET type from the column type, nullable when the column accepts NULL; summary from the column comment;
    /// the setter keeps the value before the first change (only after the entity is read or written) and marks the bit of the column (its position in the table) in the field of its 64 columns.</template>
    public int Id { get => field; set { if (_isStored && !IsColumnChanged(0)) SetOriginalValue(0, field); field = value; _changedColumns |= 1UL << 0; } }

    /// <summary>
    /// Required text
    /// </summary>
    public string Name { get => field; set { if (_isStored && !IsColumnChanged(1)) SetOriginalValue(1, field); field = value; _changedColumns |= 1UL << 1; } } = string.Empty;

    /// <summary>
    /// Optional text
    /// </summary>
    public string? Notes { get => field; set { if (_isStored && !IsColumnChanged(2)) SetOriginalValue(2, field); field = value; _changedColumns |= 1UL << 2; } }

    /// <summary>
    /// Date and time of creation
    /// </summary>
    public DateTime CreatedAt { get => field; set { if (_isStored && !IsColumnChanged(3)) SetOriginalValue(3, field); field = value; _changedColumns |= 1UL << 3; } }

    /// <summary>
    /// Publication status
    /// </summary>
    /// <template>An ENUM column has the enumeration of the table as its type.</template>
    public TemplateEnums.Status Status { get => field; set { if (_isStored && !IsColumnChanged(4)) SetOriginalValue(4, field); field = value; _changedColumns |= 1UL << 4; } }

    /// <summary>
    /// Date and time of the last change, set by the database
    /// </summary>
    public DateTime UpdatedAt { get => field; set { if (_isStored && !IsColumnChanged(5)) SetOriginalValue(5, field); field = value; _changedColumns |= 1UL << 5; } }

    /// <summary>
    /// Length of the name, computed by the database
    /// </summary>
    /// <template>A generated column has an internal setter that marks nothing: only the crudder sets it, with the value read from the database.</template>
    public int NameLength { get; internal set; }

    /// <summary>
    /// Gets whether a column was set since the entity was created, read or written
    /// </summary>
    /// <param name="column">The position of the column in the table, from zero</param>
    /// <returns>True if the column was set</returns>
    /// <template>With more fields, the field is chosen by column / 64 and the bit by column % 64.</template>
    internal bool IsColumnChanged(int column) => (_changedColumns & (1UL << (column % 64))) != 0;

    /// <summary>
    /// Gets the value of a column before its first change since the entity was created, read or written
    /// </summary>
    /// <param name="column">The position of the column in the table, from zero</param>
    /// <returns>The value, or null when the column did not change or the entity was not read or written (e.g. built by hand)</returns>
    internal object? GetOriginalValue(int column) => _originalValues?[column];

    /// <summary>
    /// Keeps the value of a column before its first change
    /// </summary>
    /// <param name="column">The position of the column in the table, from zero</param>
    /// <param name="value">The value before the change</param>
    /// <template>The array has one item for each column.</template>
    private void SetOriginalValue(int column, object? value)
    {
        _originalValues ??= new object?[7];
        _originalValues[column] = value;
    }

    /// <summary>
    /// Marks every column as set, e.g. to insert again an entity read from the database
    /// </summary>
    /// <template>With more fields, every field is set.</template>
    public void MarkAllColumnsChanged() => _changedColumns = ulong.MaxValue;

    /// <summary>
    /// Marks every column as not changed, after the entity is read or written, and forgets the original values: from now on the setters keep them
    /// </summary>
    /// <template>With more fields, every field is cleared.</template>
    internal void ClearChangedColumns()
    {
        _changedColumns = 0;
        _originalValues = null;
        _isStored = true;
    }
}
