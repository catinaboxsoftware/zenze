using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Zenze.Queries.Expressions;
using Zenze.Queries.Indexes;
using Zenze.Queries.Mapping;

namespace Zenze.Queries;

/// <summary>
/// An UPDATE query, independent of the database: the SQL dialect is chosen only when the query is built
/// </summary>
public sealed class UpdateQuery : DataChangeQueryBase<UpdateQuery>
{
    /// <summary>
    /// Assignments of the SET clause, in order: the column as written with more tables, the mapped column (whose unqualified name is read when the query is built), and the value
    /// </summary>
    private readonly List<(IQueryStub Column, IColumnMap? MappedColumn, ISqlExpression Value)> _assignments = [];

    /// <summary>
    /// Whether the rows the database would refuse are skipped, as the database does it (<see cref="Ignore"/>)
    /// </summary>
    private bool _isIgnore;

    /// <summary>
    /// Adds a table to update; more tables, like joins, are supported only by some databases (e.g. MySQL)
    /// </summary>
    /// <param name="tableName">The table name, optionally qualified with the schema</param>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="indexHint">The index hints of the table, or null for none</param>
    /// <returns>The updated query</returns>
    public UpdateQuery Update(string tableName, string? alias = null, IndexHint? indexHint = null)
    {
        AddSourceTable(WithHints(NamedTable((tableName, alias)), indexHint));
        return Self;
    }

    /// <summary>
    /// Adds a mapped table to update; its alias is the one of the map instance
    /// </summary>
    /// <param name="table">The mapped table</param>
    /// <param name="indexHint">The index hints of the table, or null for none</param>
    /// <returns>The updated query</returns>
    public UpdateQuery Update(ITableMap table, IndexHint? indexHint = null)
    {
        AddSourceTable(WithHints(MappedTable(table), indexHint));
        return Self;
    }

    /// <summary>
    /// Sets a column to a value, written as a parameter; an expression or a mapped column is written as-is (e.g. <c>Set("updated_at", SqlExpression.CurrentTimestamp())</c>)
    /// </summary>
    /// <param name="columnName">The column name; qualify it only when updating more tables, since standard SQL does not accept a qualified column in SET</param>
    /// <param name="value">The new value</param>
    /// <returns>The updated query</returns>
    public UpdateQuery Set(string columnName, object? value)
    {
        if (String.IsNullOrWhiteSpace(columnName)) throw new ArgumentException("The column name cannot be empty", nameof(columnName));
        _assignments.Add((new ColumnExpression(columnName), null, SqlExpression.Arg(value)));
        return Self;
    }

    /// <summary>
    /// Sets a mapped column without a .NET type to a value, written as a parameter; an expression or a mapped column is written as-is.
    /// The column is qualified with its table only when the query updates more tables. The typed columns of the generated maps use the typed overloads.
    /// </summary>
    /// <param name="column">The mapped column</param>
    /// <param name="value">The new value</param>
    /// <returns>The updated query</returns>
    public UpdateQuery Set(IUntypedColumnMap column, object? value)
    {
        _assignments.Add((column, column, SqlExpression.Arg(value)));
        return Self;
    }

    /// <summary>
    /// Sets a typed column to a value of its type, written as the database stores it (e.g. an enumeration as its text); another type is a compile error
    /// </summary>
    /// <typeparam name="T">The .NET type of the column</typeparam>
    /// <param name="column">The typed column</param>
    /// <param name="value">The new value, also null for a nullable column</param>
    /// <returns>The updated query</returns>
    [OverloadResolutionPriority(1)]
    public UpdateQuery Set<T>(ColumnMap<T> column, T value)
    {
        _assignments.Add((column, column, SqlExpression.Arg(column.GetDbValue(value))));
        return Self;
    }

    /// <summary>
    /// Sets a typed column to another typed column or expression of the same type, written as it is
    /// </summary>
    /// <typeparam name="T">The .NET type of the column</typeparam>
    /// <param name="column">The typed column</param>
    /// <param name="other">The other column or expression, of the same type</param>
    /// <returns>The updated query</returns>
    public UpdateQuery Set<T>(ColumnMap<T> column, ITypedExpression<T> other)
    {
        _assignments.Add((column, column, other));
        return Self;
    }

    /// <summary>
    /// Sets a nullable typed column to a typed column or expression of its type without nullability (e.g. an <c>int?</c> column to an <c>int</c> one), written as it is
    /// </summary>
    /// <typeparam name="T">The .NET type of the column, without nullability</typeparam>
    /// <param name="column">The nullable typed column</param>
    /// <param name="other">The other column or expression</param>
    /// <returns>The updated query</returns>
    public UpdateQuery Set<T>(ColumnMap<T?> column, ITypedExpression<T> other) where T : struct
    {
        _assignments.Add((column, column, other));
        return Self;
    }

    /// <summary>
    /// Sets a typed column to an expression without a type, written as it is (e.g. <c>Set(o.UpdatedAt, SqlExpression.CurrentTimestamp())</c>)
    /// </summary>
    /// <typeparam name="T">The .NET type of the column</typeparam>
    /// <param name="column">The typed column</param>
    /// <param name="value">The expression</param>
    /// <returns>The updated query</returns>
    public UpdateQuery Set<T>(ColumnMap<T> column, IUntypedExpression value)
    {
        _assignments.Add((column, column, value));
        return Self;
    }

    /// <summary>
    /// Skips the rows the database would refuse, with the native form of the database: <c>UPDATE IGNORE</c> on MySQL and MariaDB, which also turns other errors
    /// into warnings, <c>UPDATE OR IGNORE</c> on SQLite; PostgreSQL has no such UPDATE, and the query is refused when it is built
    /// </summary>
    /// <returns>The updated query</returns>
    public UpdateQuery Ignore()
    {
        _isIgnore = true;
        return Self;
    }

    /// <inheritdoc />
    private protected override void AppendQuery(QueryBuildContext ctx)
    {
        CheckTablesAndFilter(ctx);
        if (_assignments.Count == 0) throw new InvalidOperationException("The UPDATE must set at least one column with Set");

        //scrivo le tabelle con i join e poi le assegnazioni
        AppendHeader(ctx);
        ctx.Sql.Append("UPDATE ");
        AppendHints(ctx);
        if (_isIgnore) ctx.Dialect.AppendIgnore(ctx, isInsert: false);
        AppendTablesAndJoins(ctx);
        ctx.Sql.Append(" SET ");
        for (int i = 0; i < _assignments.Count; i++)
        {
            if (i > 0) ctx.Sql.Append(", ");
            //scrivo una colonna mappata senza tabella quando aggiorno una sola tabella, perché lo standard non ammette colonne qualificate in SET
            if (!IsMultiTable && _assignments[i].MappedColumn is { } mappedColumn) ctx.Sql.Append(ctx.Dialect.WrapColumnName(mappedColumn.Name));
            else _assignments[i].Column.AppendQueryStub(ctx);
            ctx.Sql.Append(" = ");
            _assignments[i].Value.AppendQueryStub(ctx);
        }

        AppendWhere(ctx);
        AppendOrderAndLimit(ctx);
    }
}
