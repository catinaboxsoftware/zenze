using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;

namespace Zenze.Queries.Statements;

/// <summary>
/// Represents an INSERT query, independent of the database: the SQL dialect is chosen only when the query is built
/// </summary>
public sealed class InsertQuery : QueryBase<InsertQuery>
{
    /// <summary>
    /// Holds the name of the table the rows are inserted into, when given by name
    /// </summary>
    private string? _tableName;

    /// <summary>
    /// Holds the mapped table the rows are inserted into, when given by map: its qualified name is read when the query is built
    /// </summary>
    private TableMapBase? _table;

    /// <summary>
    /// Holds the sources of the rows, in order, read when the query is built: a row written with <c>Values</c> or the items of <c>Rows</c>
    /// </summary>
    private readonly List<Func<IEnumerable<List<(ColumnReference Column, ISqlExpression Value)>>>> _rowSources = [];

    /// <summary>
    /// Holds the row <c>Values</c> adds to, or null when the next <c>Values</c> starts a new one (at the start and after <c>Rows</c>)
    /// </summary>
    private List<(ColumnReference Column, ISqlExpression Value)>? _currentRow;

    /// <summary>
    /// Holds the query returning the rows, for INSERT ... SELECT, or null for a list of values
    /// </summary>
    private IQuery? _source;

    /// <summary>
    /// Holds the columns filled by the query of INSERT ... SELECT, in the order of its columns
    /// </summary>
    private readonly List<ColumnReference> _sourceColumns = [];

    /// <summary>
    /// Holds the columns of the inserted rows the query returns (RETURNING), empty for none
    /// </summary>
    private readonly List<ColumnReference> _returningColumns = [];

    /// <summary>
    /// Holds the handling of unique key conflicts, or null to raise an error
    /// </summary>
    private InsertConflict? _conflict;

    /// <summary>
    /// Sets the table the rows are inserted into (<c>INSERT INTO</c>)
    /// </summary>
    /// <param name="tableName">The table name, optionally qualified with the schema</param>
    /// <returns>The updated query</returns>
    public InsertQuery Into(string tableName)
    {
        if (String.IsNullOrWhiteSpace(tableName)) throw new ArgumentException("The table name cannot be empty", nameof(tableName));
        _tableName = tableName;
        _table = null;
        return Self;
    }

    /// <summary>
    /// Sets the mapped table the rows are inserted into, with its schema; its alias is not used, since INSERT does not accept one
    /// </summary>
    /// <param name="table">The mapped table</param>
    /// <returns>The updated query</returns>
    public InsertQuery Into(TableMapBase table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
        _tableName = null;
        return Self;
    }

    /// <summary>
    /// Adds values to the current row, each with its column, written as parameters; an expression or a mapped column is written as-is
    /// (e.g. <c>Values(("id", 1), ("created_at", SqlExpression.CurrentTimestamp()))</c>). The first row sets the columns of the INSERT;
    /// the following rows, started with <see cref="NextRow"/>, must have the same columns, in any order. After <c>Rows</c>, <c>Values</c> starts a new row.
    /// </summary>
    /// <param name="values">The columns with their values</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when there are no values, a column name is empty or a column is already in the row</exception>
    public InsertQuery Values(params (string Column, object? Value)[] values)
    {
        if (values.Length == 0 || values.Any(value => String.IsNullOrWhiteSpace(value.Column))) throw new ArgumentException("At least one value is required, and no column name can be empty", nameof(values));
        return AddValues([.. values.Select(value => (new ColumnReference(value.Column), value.Value))]);
    }

    /// <summary>
    /// Adds the value of a typed column to the current row, written as the database stores it (e.g. an enumeration as its text); another type is a compile error
    /// (e.g. <c>Value(u.Email, "a@x.it").Value(u.Status, UserEnums.Status.Active)</c>). The rows follow the rules of <see cref="Values(ValueTuple{string, object}[])"/>.
    /// </summary>
    /// <typeparam name="T">The .NET type of the column</typeparam>
    /// <param name="column">The typed column; only its name is written</param>
    /// <param name="value">The value, also null for a nullable column</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when the column is already in the row</exception>
    [OverloadResolutionPriority(1)]
    public InsertQuery Value<T>(ColumnMap<T> column, T value) => AddValues([(new ColumnReference(column), column.GetDbValue(value))]);

    /// <summary>
    /// Adds the value of a typed column to the current row as an expression without a type, written as it is (e.g. <c>Value(o.CreatedAt, SqlExpression.CurrentTimestamp())</c>)
    /// </summary>
    /// <typeparam name="T">The .NET type of the column</typeparam>
    /// <param name="column">The typed column; only its name is written</param>
    /// <param name="value">The expression</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when the column is already in the row</exception>
    public InsertQuery Value<T>(ColumnMap<T> column, IUntypedExpression value) => AddValues([(new ColumnReference(column), value)]);

    /// <summary>
    /// Starts a new row, whose values are added with the following calls to <c>Values</c>
    /// </summary>
    /// <returns>The updated query</returns>
    /// <exception cref="InvalidOperationException">Thrown when there are no rows yet or the current row has no values yet</exception>
    public InsertQuery NextRow()
    {
        if (_rowSources.Count == 0 || _currentRow?.Count == 0) throw new InvalidOperationException("Add the values of the current row before starting the next one");
        List<(ColumnReference Column, ISqlExpression Value)> row = [];
        _currentRow = row;
        _rowSources.Add(() => [row]);
        return Self;
    }

    /// <summary>
    /// Adds one row for each item, with the values given by a function (e.g. <c>Rows(orders, order =&gt; [("id", order.Id), ("total", order.Total)])</c>):
    /// the rows follow the ones added before, with the same columns. The items are read when the query is built, so the rows follow the sequence as it is then.
    /// </summary>
    /// <typeparam name="TItem">The type of the items</typeparam>
    /// <param name="items">The items, one row each</param>
    /// <param name="values">Gives the columns with their values of an item</param>
    /// <returns>The updated query</returns>
    public InsertQuery Rows<TItem>(IEnumerable<TItem> items, Func<TItem, (string Column, object? Value)[]> values) => AddRowSource(items, item => values(item).Select(value => (new ColumnReference(value.Column), value.Value)));

    /// <summary>
    /// Adds one row for each item, with the values of the typed columns written by a function on the row, each checked for its type and written as the database stores it
    /// (e.g. <c>Rows(orders, (row, order) =&gt; row.Value(o.Id, order.Id).Value(o.Total, order.Total))</c>); the items are read when the query is built
    /// </summary>
    /// <typeparam name="TItem">The type of the items</typeparam>
    /// <param name="items">The items, one row each</param>
    /// <param name="values">Writes the values of an item on its row</param>
    /// <returns>The updated query</returns>
    public InsertQuery Rows<TItem>(IEnumerable<TItem> items, Action<InsertRow, TItem> values) => AddRowSource(items, item =>
    {
        InsertRow row = new();
        values(row, item);
        return row.Values;
    });

    /// <summary>
    /// Inserts the rows returned by a query (<c>INSERT INTO t (a, b) SELECT ...</c>) instead of a list of values
    /// </summary>
    /// <param name="query">The query returning the rows, with one column for each inserted column, in the same order</param>
    /// <param name="columnNames">The inserted columns, at least one</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when there are no columns or a name is empty</exception>
    public InsertQuery Select(IQuery query, params string[] columnNames)
    {
        if (columnNames.Length == 0 || columnNames.Any(String.IsNullOrWhiteSpace)) throw new ArgumentException("At least one column name is required, and none can be empty", nameof(columnNames));
        return SetSource(query, [.. columnNames.Select(columnName => new ColumnReference(columnName))]);
    }

    /// <summary>
    /// Inserts the rows returned by a query into mapped columns, as <see cref="Select(IQuery, string[])"/>
    /// </summary>
    /// <param name="query">The query returning the rows, with one column for each inserted column, in the same order</param>
    /// <param name="columns">The inserted mapped columns, at least one; only their names are written</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when there are no columns or a column is null</exception>
    public InsertQuery Select(IQuery query, params ColumnMapBase[] columns)
    {
        if (columns.Length == 0 || columns.Any(column => column is null)) throw new ArgumentException("At least one column is required, and none can be null", nameof(columns));
        return SetSource(query, [.. columns.Select(column => new ColumnReference(column))]);
    }

    /// <summary>
    /// Updates the existing row with the new values when a row conflicts on a unique key (upsert)
    /// </summary>
    /// <param name="keyColumns">The columns of the unique key that detects the conflict; required by standard SQL and SQL Server, ignored by MySQL, which checks every unique key</param>
    /// <param name="updateColumns">The columns updated with the new values, at least one</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when no column to update is given</exception>
    [OverloadResolutionPriority(1)]
    public InsertQuery OnConflictUpdate(string[] keyColumns, params string[] updateColumns)
    {
        if (updateColumns.Length == 0) throw new ArgumentException("At least one column to update is required", nameof(updateColumns));
        _conflict = new InsertConflict(keyColumns, updateColumns);
        return Self;
    }

    /// <summary>
    /// Updates the existing row with the new values when a row conflicts on a unique key, as <see cref="OnConflictUpdate(string[], string[])"/>, with mapped columns
    /// (e.g. <c>OnConflictUpdate([p.Code], p.Quantity, p.Price)</c>: when a row with the same code exists, its quantity and price are updated)
    /// </summary>
    /// <param name="keyColumns">The mapped columns of the unique key that detects the conflict; required by standard SQL and SQL Server, ignored by MySQL, which checks every unique key</param>
    /// <param name="updateColumns">The mapped columns updated with the new values, at least one; only their names are written</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when no column to update is given or a column is null</exception>
    public InsertQuery OnConflictUpdate(ColumnMapBase[] keyColumns, params ColumnMapBase[] updateColumns)
    {
        if (updateColumns.Length == 0 || updateColumns.Any(column => column is null)) throw new ArgumentException("At least one column to update is required, and none can be null", nameof(updateColumns));
        _conflict = new InsertConflict(GetKeyNames(keyColumns), [.. updateColumns.Select(column => column.Name)]);
        return Self;
    }

    /// <summary>
    /// Keeps the existing row, without errors, when a row conflicts on a unique key; other errors are still raised
    /// </summary>
    /// <param name="keyColumns">The columns of the unique key that detects the conflict, optional except on SQL Server; ignored by MySQL, which checks every unique key</param>
    /// <returns>The updated query</returns>
    /// <remarks>With <see cref="Select(IQuery, string[])"/> on MySQL, a source query reading the target table itself must give it an alias, otherwise the table name is ambiguous.</remarks>
    [OverloadResolutionPriority(1)]
    public InsertQuery OnConflictIgnore(params string[] keyColumns)
    {
        _conflict = new InsertConflict(keyColumns, []);
        return Self;
    }

    /// <summary>
    /// Keeps the existing row, without errors, when a row conflicts on a unique key, as <see cref="OnConflictIgnore(string[])"/>, with mapped columns (e.g. <c>OnConflictIgnore(p.Code)</c>)
    /// </summary>
    /// <param name="keyColumns">The mapped columns of the unique key that detects the conflict; only their names are written; required by SQL Server, ignored by MySQL, which checks every unique key</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when a column is null</exception>
    public InsertQuery OnConflictIgnore(params ColumnMapBase[] keyColumns)
    {
        _conflict = new InsertConflict(GetKeyNames(keyColumns), []);
        return Self;
    }

    /// <summary>
    /// Skips the rows the database would refuse, with the native form of the database: <c>INSERT IGNORE</c> on MySQL and MariaDB, which also turns other errors
    /// into warnings, <c>INSERT OR IGNORE</c> on SQLite, which also skips NOT NULL and CHECK violations, <c>ON CONFLICT DO NOTHING</c> on PostgreSQL,
    /// which skips only the unique key and exclusion constraint conflicts; SQL Server has no such form and refuses it. To skip only the unique key conflicts on every database, use <see cref="OnConflictIgnore(string[])"/>.
    /// It cannot be combined with OnConflictUpdate or OnConflictIgnore. It adds the <see cref="IgnoreModifier"/>.
    /// </summary>
    /// <returns>The updated query</returns>
    public InsertQuery Ignore() => AddModifier(IgnoreModifier.Instance);

    /// <summary>
    /// Adds columns of the inserted rows that the query returns, as with RETURNING (e.g. the generated key, <c>RETURNING id</c>), read as rows or as a scalar.
    /// Supported by PostgreSQL, MariaDB, SQLite and SQL Server; refused by the dialects of the databases without RETURNING, such as MySQL.
    /// </summary>
    /// <param name="columnNames">The column names, at least one</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when there are no names or a name is empty</exception>
    public InsertQuery Returning(params string[] columnNames)
    {
        if (columnNames.Length == 0 || columnNames.Any(String.IsNullOrWhiteSpace)) throw new ArgumentException("At least one column name is required, and none can be empty", nameof(columnNames));
        _returningColumns.AddRange(columnNames.Select(columnName => new ColumnReference(columnName)));
        return Self;
    }

    /// <summary>
    /// Adds mapped columns of the inserted rows that the query returns, as <see cref="Returning(string[])"/>
    /// </summary>
    /// <param name="columns">The mapped columns, at least one; only their names are written</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when there are no columns or a column is null</exception>
    public InsertQuery Returning(params ColumnMapBase[] columns)
    {
        if (columns.Length == 0 || columns.Any(column => column is null)) throw new ArgumentException("At least one column is required, and none can be null", nameof(columns));
        _returningColumns.AddRange(columns.Select(column => new ColumnReference(column)));
        return Self;
    }

    /// <inheritdoc />
    /// <remarks>Null when the query returns rows, which are the count</remarks>
    internal override TableMapBase? ChangedTable => _returningColumns.Count == 0 ? _table : null;

    /// <inheritdoc />
    private protected override void AppendQuery(QueryBuildContext ctx)
    {
        //leggo ora la tabella e le righe, comprese le sequenze di Rows, e controllo che la query sia completa: tabella e righe da una sola delle due fonti
        string tableName = _table?.QualifiedName ?? _tableName ?? throw new InvalidOperationException("The table of the INSERT must be set with Into");
        List<List<(ColumnReference Column, ISqlExpression Value)>> sourceRows = [.. _rowSources.SelectMany(rowSource => rowSource())];
        if ((sourceRows.Count > 0) == (_source != null)) throw new InvalidOperationException("The rows of the INSERT must come either from Values or Rows, or from Select");
        if (sourceRows.Any(row => row.Count == 0)) throw new InvalidOperationException("A row of the INSERT has no values: remove the NextRow before it, or give values to the items of Rows");
        if (sourceRows.Any(row => row.Any(item => String.IsNullOrWhiteSpace(item.Column.GetName())))) throw new InvalidOperationException("A column name of the INSERT is empty");
        if (Modifiers.Contains(IgnoreModifier.Instance) && _conflict != null) throw new InvalidOperationException("Ignore cannot be combined with OnConflictUpdate or OnConflictIgnore: use one of them");

        //prendo le colonne dalla query o dalla prima riga, e metto i valori delle altre righe nello stesso ordine, abbinandoli per nome
        List<string> columns = _source != null ? [.. _sourceColumns.Select(column => column.GetName())] : [.. sourceRows[0].Select(item => item.Column.GetName())];
        HashSet<string> columnSet = new(columns, StringComparer.OrdinalIgnoreCase);
        List<ISqlExpression[]> rows = [];
        for (int i = 0; i < sourceRows.Count; i++)
        {
            //se la riga ripete una colonna o non ha le stesse colonne della prima la rifiuto, indicando la colonna
            string? repeated = sourceRows[i].GroupBy(item => item.Column.GetName(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1)?.Key;
            if (repeated != null) throw new InvalidOperationException($"The row {i + 1} of the INSERT has the column {repeated} more times");
            Dictionary<string, ISqlExpression> rowValues = sourceRows[i].ToDictionary(item => item.Column.GetName(), item => item.Value, StringComparer.OrdinalIgnoreCase);
            string? missing = columns.FirstOrDefault(column => !rowValues.ContainsKey(column));
            string? extra = rowValues.Keys.FirstOrDefault(column => !columnSet.Contains(column));
            if (missing != null || extra != null) throw new InvalidOperationException($"The row {i + 1} of the INSERT does not have the columns of the first row: {(missing != null ? $"{missing} is missing" : $"{extra} is not in the first row")}");
            rows.Add([.. columns.Select(column => rowValues[column])]);
        }

        //lascio scrivere l'intero INSERT al dialetto che ne ha una forma propria
        AppendHeader(ctx);
        List<string> returningColumns = [.. _returningColumns.Select(column => column.GetName())];
        if (ctx.Dialect.AppendInsert(ctx, new InsertStatement(tableName, _table, columns, rows, _source, _conflict, returningColumns, Modifiers, Hints))) return;

        //scrivo la destinazione e le colonne
        ctx.Sql.Append("INSERT ");
        AppendHints(ctx);

        //scrivo i modificatori; dove il database non ha la forma nativa di Ignore, salto le righe in conflitto con ON CONFLICT DO NOTHING
        InsertConflict? conflict = AppendModifiers(ctx, QueryKind.Insert) ? new InsertConflict([], []) : _conflict;
        ctx.Sql.Append("INTO ").Append(ctx.Dialect.WrapTableName(tableName))
            .Append(" (").Append(string.Join(", ", columns.Select(ctx.Dialect.WrapColumnName))).Append(')');

        //scrivo le righe, dalla query o come lista di valori
        if (_source != null)
        {
            ctx.Sql.Append(' ');
            ctx.Dialect.AppendInsertSelect(ctx, _source, conflict != null);
        }
        else
        {
            ctx.Sql.Append(" VALUES ");
            for (int i = 0; i < rows.Count; i++)
            {
                if (i > 0) ctx.Sql.Append(", ");
                ctx.Sql.Append('(');
                AppendList(ctx, rows[i]);
                ctx.Sql.Append(')');
            }
        }

        if (conflict != null) ctx.Dialect.AppendInsertConflict(ctx, tableName, conflict, columns, fromSelect: _source != null);

        if (returningColumns.Count > 0) ctx.Dialect.AppendReturning(ctx, returningColumns);
    }

    /// <summary>
    /// Gets the names of the mapped columns of a unique key
    /// </summary>
    /// <param name="keyColumns">The mapped columns</param>
    /// <returns>The column names</returns>
    /// <exception cref="ArgumentException">Thrown when a column is null</exception>
    private static string[] GetKeyNames(ColumnMapBase[] keyColumns) => keyColumns.Any(column => column is null) ? throw new ArgumentException("A column of the key cannot be null", nameof(keyColumns)) : [.. keyColumns.Select(column => column.Name)];

    /// <summary>
    /// Adds values to the current row, or to a new row when there is none, after checking that no column is repeated
    /// </summary>
    /// <param name="values">The columns with their values</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentException">Thrown when a column is already in the row</exception>
    private InsertQuery AddValues(List<(ColumnReference Column, object? Value)> values)
    {
        //controllo tutte le colonne prima di aggiungerne una, così una colonna ripetuta non lascia la riga a metà
        IEnumerable<string> rowColumns = _currentRow == null ? [] : _currentRow.Select(item => item.Column.GetName());
        string? repeated = rowColumns.Concat(values.Select(value => value.Column.GetName())).GroupBy(column => column, StringComparer.OrdinalIgnoreCase).FirstOrDefault(group => group.Count() > 1)?.Key;
        if (repeated != null) throw new ArgumentException($"The column {repeated} is already in the row", nameof(values));

        //apro una riga se non ce n'è una corrente, all'inizio o dopo Rows
        if (_currentRow == null)
        {
            List<(ColumnReference Column, ISqlExpression Value)> row = [];
            _currentRow = row;
            _rowSources.Add(() => [row]);
        }
        _currentRow.AddRange(values.Select(value => (value.Column, SqlExpression.ToArgument(value.Value))));
        return Self;
    }

    /// <summary>
    /// Adds the rows of a sequence of items, read when the query is built; an empty row opened by <see cref="NextRow"/> just before is replaced by them
    /// </summary>
    /// <typeparam name="TItem">The type of the items</typeparam>
    /// <param name="items">The items, one row each</param>
    /// <param name="values">Gives the columns with their values of an item</param>
    /// <returns>The updated query</returns>
    private InsertQuery AddRowSource<TItem>(IEnumerable<TItem> items, Func<TItem, IEnumerable<(ColumnReference Column, object? Value)>> values)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(values);
        if (_currentRow?.Count == 0) _rowSources.RemoveAt(_rowSources.Count - 1);
        _currentRow = null;
        _rowSources.Add(() => items.Select(item => values(item).Select(value => (value.Column, SqlExpression.ToArgument(value.Value))).ToList()));
        return Self;
    }

    /// <summary>
    /// Sets the query and the columns of INSERT ... SELECT
    /// </summary>
    /// <param name="query">The query returning the rows</param>
    /// <param name="columns">The inserted columns</param>
    /// <returns>The updated query</returns>
    private InsertQuery SetSource(IQuery query, List<ColumnReference> columns)
    {
        ArgumentNullException.ThrowIfNull(query);
        _source = query;
        _sourceColumns.Clear();
        _sourceColumns.AddRange(columns);
        return Self;
    }
}
