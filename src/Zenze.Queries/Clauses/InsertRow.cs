using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;

namespace Zenze.Queries.Clauses;

/// <summary>
/// Represents the values of one row of an INSERT written by <c>Rows(items, (row, item) =&gt; ...)</c>: the typed columns accept only values of their type,
/// written as the database stores them, the columns by name accept any value
/// </summary>
public sealed class InsertRow
{
    /// <summary>
    /// Gets the columns of the row with their values, in the order they were added
    /// </summary>
    internal List<(ColumnReference Column, object? Value)> Values { get; } = [];

    /// <summary>
    /// Adds the value of a typed column, written as the database stores it (e.g. an enumeration as its text)
    /// </summary>
    /// <typeparam name="T">The .NET type of the column</typeparam>
    /// <param name="column">The typed column; only its name is written</param>
    /// <param name="value">The value, also null for a nullable column</param>
    /// <returns>The row</returns>
    [OverloadResolutionPriority(1)]
    public InsertRow Value<T>(ColumnMap<T> column, T value)
    {
        Values.Add((new ColumnReference(column), column.GetDbValue(value)));
        return this;
    }

    /// <summary>
    /// Adds the value of a typed column as an expression without a type, written as it is
    /// </summary>
    /// <typeparam name="T">The .NET type of the column</typeparam>
    /// <param name="column">The typed column; only its name is written</param>
    /// <param name="value">The expression</param>
    /// <returns>The row</returns>
    public InsertRow Value<T>(ColumnMap<T> column, IUntypedExpression value)
    {
        Values.Add((new ColumnReference(column), value));
        return this;
    }

    /// <summary>
    /// Adds the value of a column by name, written as a parameter; an expression is written as it is
    /// </summary>
    /// <param name="columnName">The column name</param>
    /// <param name="value">The value</param>
    /// <returns>The row</returns>
    /// <exception cref="ArgumentException">Thrown when the column name is empty</exception>
    public InsertRow Value(string columnName, object? value)
    {
        if (String.IsNullOrWhiteSpace(columnName)) throw new ArgumentException("The column name cannot be empty", nameof(columnName));
        Values.Add((new ColumnReference(columnName), value));
        return this;
    }
}
