using System;
using System.Collections.Generic;
using System.Linq;
using Zenze.Queries.Clauses;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;
using Zenze.Queries.Predicates;

namespace Zenze.Queries.Statements;

/// <summary>
/// Represents a SELECT query, independent of the database: the SQL dialect is chosen only when the query is built
/// </summary>
public sealed class SelectQuery : FilteredQueryBase<SelectQuery>
{
    /// <summary>
    /// Holds the selected columns; empty means all columns (*)
    /// </summary>
    private List<SelectColumn> _selectColumns = [];

    /// <summary>
    /// Holds the conditions of the HAVING clause
    /// </summary>
    private PredicateCollection _havingPredicateCollection = new PredicateCollection();

    /// <summary>
    /// Holds the columns and expressions of the ORDER BY clause
    /// </summary>
    private List<OrderByColumn> _orderByColumns = [];

    /// <summary>
    /// Holds the maximum number of rows to return, or null for no limit
    /// </summary>
    private long? _limit;

    /// <summary>
    /// Holds the number of rows to skip, or null for none
    /// </summary>
    private long? _offset;

    /// <summary>
    /// Holds whether duplicate rows are removed (SELECT DISTINCT)
    /// </summary>
    private bool _distinct;

    /// <summary>
    /// Holds the columns and expressions of the GROUP BY clause
    /// </summary>
    private List<GroupByColumn> _groupByColumns = [];

    /// <summary>
    /// Holds the queries combined with UNION, INTERSECT or EXCEPT, in order
    /// </summary>
    private List<(SetOperation Operation, IQuery Query, bool All)> _setOperations = [];

    /// <summary>
    /// Holds the row lock, or null for none
    /// </summary>
    private RowLock? _lock;

    /// <summary>
    /// Holds the common table expressions of the WITH clause
    /// </summary>
    private List<CommonTableExpression> _ctes = [];

    /// <summary>
    /// Holds whether the WITH clause is recursive
    /// </summary>
    private bool _recursiveCtes;

    /// <summary>
    /// Holds the super-aggregate rows added to the GROUP BY result (ROLLUP or CUBE)
    /// </summary>
    private GroupingMode _groupingMode;

    /// <summary>
    /// Holds the grouping sets, which replace the GROUP BY columns
    /// </summary>
    private List<List<GroupByColumn>> _groupingSets = [];

    /// <summary>
    /// Gets whether the query is sorted, for the dialects that write a sorted query combined with another one in a different form (e.g. SQL Server)
    /// </summary>
    public bool IsSorted => _orderByColumns.Count > 0;

    /// <summary>
    /// Adds a table to the FROM clause of the query, with an optional alias
    /// </summary>
    /// <param name="tableName">The table name, optionally qualified with the schema</param>
    /// <param name="alias">The alias, or null for none</param>
    public SelectQuery From(string tableName, string? alias = null)
    {
        AddSourceTable(CreateNamedTable((tableName, alias)));
        return Self;
    }

    /// <summary>
    /// Adds a mapped table to the FROM clause of the query; its alias is the one of the map instance
    /// </summary>
    /// <param name="table">The mapped table</param>
    public SelectQuery From(TableMapBase table)
    {
        AddSourceTable(CreateMappedTable(table));
        return Self;
    }

    /// <summary>
    /// Gets the collection of predicates for the HAVING clause
    /// </summary>
    public PredicateCollection GetHaving() => _havingPredicateCollection;

    /// <summary>
    /// Creates a new query counting the rows this query returns without paging (e.g. the total for a paged list).
    /// ORDER BY, LIMIT / OFFSET and locks are dropped; CTEs, tags, explicit parameters, table hints and optimizer hints are kept.
    /// When only FROM, JOIN and WHERE determine the rows, the count is direct (<c>SELECT COUNT(*) FROM ... WHERE ...</c>);
    /// with DISTINCT, GROUP BY, HAVING, UNION or aggregates in the select list, the query is counted as a derived table
    /// (<c>SELECT COUNT(*) FROM (SELECT ...) AS count_source</c>), whose selected columns must have distinct names.
    /// Later changes to this query do not change the count query.
    /// </summary>
    /// <param name="alias">The optional alias of the count column</param>
    /// <returns>A new count query</returns>
    public SelectQuery CreateCountQuery(string? alias = null)
    {
        var countQuery = new SelectQuery();

        //copio tag, CTE e parametri espliciti sulla query esterna e scarto ORDER BY, paginazione e lock, inutili al conteggio
        countQuery.Tags.AddRange(Tags);
        countQuery.Prepared = Prepared;
        countQuery._ctes.AddRange(_ctes);
        countQuery._recursiveCtes = _recursiveCtes;
        foreach (var (name, value) in Parameters)
        {
            countQuery.Parameters[name] = value;
        }
        countQuery.SelectCount(alias);

        if (_distinct || _groupByColumns.Count > 0 || _havingPredicateCollection.LinkedPredicates.Count > 0 || _setOperations.Count > 0 || _groupingSets.Count > 0 || Tables.Count == 0 || _selectColumns.Any(CanAggregate))
        {
            //se DISTINCT, GROUP BY, HAVING, UNION o aggregate cambiano il numero di righe, conto le righe della query come tabella derivata
            SelectQuery sourceQuery = new();
            sourceQuery._distinct = _distinct;
            sourceQuery._selectColumns.AddRange(_selectColumns);
            sourceQuery.Tables.AddRange(Tables);
            sourceQuery.Joins.AddRange(Joins);
            sourceQuery.Where(CopyPredicates(GetWhere()));
            sourceQuery._groupByColumns.AddRange(_groupByColumns);
            sourceQuery._groupingMode = _groupingMode;
            sourceQuery._groupingSets = [.. _groupingSets.Select(set => new List<GroupByColumn>(set))];
            sourceQuery._havingPredicateCollection = CopyPredicates(_havingPredicateCollection);
            sourceQuery._setOperations.AddRange(_setOperations);
            //lascio gli hint di istruzione (es. MAX_EXECUTION_TIME) sulla query esterna e sposto gli altri nel blocco delle loro tabelle
            sourceQuery.Hints.AddRange(Hints.Where(hint => !hint.StatementLevel));
            countQuery.Hints.AddRange(Hints.Where(hint => hint.StatementLevel));
            countQuery.Tables.Add(CreateNestedTable((sourceQuery, "count_source")));
        }
        else
        {
            //altrimenti conto direttamente con gli stessi FROM, JOIN e WHERE, perché le colonne selezionate non cambiano il numero di righe
            countQuery.Tables.AddRange(Tables);
            countQuery.Joins.AddRange(Joins);
            countQuery.Where(CopyPredicates(GetWhere()));
            countQuery.Hints.AddRange(Hints);
        }
        return countQuery;
    }

    /// <summary>
    /// Tells whether a select column may contain an aggregate, which collapses the rows into one (e.g. SELECT SUM(total) FROM orders).
    /// Raw SQL and unknown expressions are assumed to contain one: a derived table is always correct, only less direct.
    /// </summary>
    private static bool CanAggregate(SelectColumn column) => column.ColumnType switch
    {
        SelectColumnType.Column or SelectColumnType.AllColumns => false,
        SelectColumnType.Expression => column.Expression is null || CanAggregate(column.Expression),
        _ => true
    };

    /// <summary>
    /// Tells whether an expression may contain an aggregate outside a window function
    /// </summary>
    private static bool CanAggregate(IQueryStub stub) => stub switch
    {
        ColumnMapBase or ColumnExpression or ValueExpression => false,
        AggregateFunctionExpression => true,
        //controllo solo gli argomenti di una window function: non riduce le righe, ma può contenere un'aggregata (es. SUM(SUM(x)) OVER ())
        WindowExpression window => window.Function.Arguments.Any(CanAggregate),
        FunctionExpression function => function.Arguments.Any(CanAggregate),
        ArithmeticExpression arithmetic => CanAggregate(arithmetic.Left) || CanAggregate(arithmetic.Right),
        CastExpression cast => CanAggregate(cast.Expression),
        CaseExpression caseExpression => caseExpression.Whens.Any(when => CanAggregate(when.Result))
            || (caseExpression.ElseResult is { } caseElse && CanAggregate(caseElse)),
        SimpleCaseExpression simpleCase => CanAggregate(simpleCase.Operand) || simpleCase.Whens.Any(when => CanAggregate(when.Value) || CanAggregate(when.Result))
            || (simpleCase.ElseResult is { } simpleElse && CanAggregate(simpleElse)),
        _ => true
    };

    /// <inheritdoc />
    private protected override void AppendQuery(QueryBuildContext ctx)
    {
        AppendHeader(ctx);

        if (_ctes.Count > 0)
        {
            if (ctx.IsNested && !ctx.Dialect.CanNestWith) throw new NotSupportedException($"{ctx.Dialect.GetType().Name} accepts a WITH clause only at the start of a statement: add the common table expression to the outer query, or write it as a subquery in From");
            ctx.Sql.Append(ctx.Dialect.GetWithKeyword(_recursiveCtes)).Append(' ');
            AppendList(ctx, _ctes);
            ctx.Sql.Append(' ');
        }

        //scrivo gli hint dell'ottimizzatore subito dopo SELECT, prima di DISTINCT
        ctx.Sql.Append("SELECT ");
        AppendHints(ctx);
        if (_distinct) ctx.Sql.Append("DISTINCT ");
        AppendModifiers(ctx, QueryKind.Select);

        //scrivo il limite subito dopo SELECT dove il database lo vuole lì, se vale per tutta la query: senza righe da saltare, o con zero righe da leggere, e senza query combinate
        bool isTop = _limit is { } limit && (_offset == null || limit == 0) && _setOperations.Count == 0 && ctx.Dialect.AppendTop(ctx, limit);
        if (_selectColumns.Count == 0) ctx.Sql.Append('*');
        else AppendList(ctx, _selectColumns);

        if (Tables.Count > 0 || Joins.Count > 0)
        {
            ctx.Sql.Append(" FROM ");

            //do alle tabelle il lock di questa query, per i dialetti che lo scrivono su ognuna, e rimetto quello della query che la contiene
            RowLock? outerLock = ctx.TableLock;
            ctx.TableLock = _lock;
            AppendTablesAndJoins(ctx);
            ctx.TableLock = outerLock;
        }

        AppendWhere(ctx);

        if (_groupingSets.Count > 0)
        {
            if (_groupByColumns.Count > 0 || _groupingMode != GroupingMode.None) throw new InvalidOperationException("GROUPING SETS replace the GROUP BY columns, ROLLUP and CUBE: they cannot be combined");
            ctx.Sql.Append(" GROUP BY ");
            ctx.Dialect.AppendGroupingSets(ctx, _groupingSets);
        }
        else if (_groupByColumns.Count > 0)
        {
            ctx.Sql.Append(" GROUP BY ");
            switch (_groupingMode)
            {
                case GroupingMode.Rollup:
                    ctx.Dialect.AppendRollup(ctx, _groupByColumns);
                    break;
                case GroupingMode.Cube:
                    ctx.Dialect.AppendCube(ctx, _groupByColumns);
                    break;
                default:
                    AppendList(ctx, _groupByColumns);
                    break;
            }
        }
        else if (_groupingMode != GroupingMode.None)
        {
            throw new InvalidOperationException($"{_groupingMode.ToString().ToUpperInvariant()} requires at least one GROUP BY column");
        }

        if (_havingPredicateCollection.LinkedPredicates.Count > 0)
        {
            ctx.Sql.Append(" HAVING ");
            _havingPredicateCollection.AppendTo(ctx);
        }

        //scrivo le query combinate tra parentesi, così hanno ORDER BY e LIMIT propri mentre quelli di questa query valgono per il risultato
        foreach (var (operation, query, all) in _setOperations)
        {
            ctx.Sql.Append(' ').Append(ctx.Dialect.GetSetOperationKeyword(operation, all)).Append(' ');
            ctx.Dialect.AppendCombinedQuery(ctx, query);
        }

        if (_orderByColumns.Count > 0)
        {
            ctx.Sql.Append(" ORDER BY ");
            AppendList(ctx, _orderByColumns);
        }

        if (_orderByColumns.Count > 0 && _limit == null && _offset == null && ctx.IsNested && !ctx.Dialect.CanSortSubqueries)
        {
            //dove il database accetta l'ordine di una sottoquery solo con la paginazione, la scrivo senza saltare righe
            ctx.Dialect.AppendPaging(ctx, null, 0, hasOrderBy: true);
        }
        if (!isTop && (_limit != null || _offset != null)) ctx.Dialect.AppendPaging(ctx, _limit, _offset, hasOrderBy: _orderByColumns.Count > 0);

        if (_lock is { } lockInfo) ctx.Dialect.AppendLock(ctx, lockInfo.Mode, lockInfo.Wait);
    }

    /// <summary>
    /// Sets whether the query returns only distinct rows (SELECT DISTINCT)
    /// </summary>
    /// <param name="distinct">Whether to select only distinct rows</param>
    /// <returns>The updated query</returns>
    public SelectQuery Distinct(bool distinct = true)
    {
        _distinct = distinct;
        return Self;
    }

    /// <summary>
    /// Selects the number of rows (COUNT(*)), with an optional alias
    /// </summary>
    /// <param name="alias">The optional alias of the column</param>
    /// <returns>The updated query</returns>
    public SelectQuery SelectCount(string? alias = null)
    {
        _selectColumns.Add(new SelectColumn { ColumnType = SelectColumnType.Raw, Raw = "COUNT(*)", Alias = alias });
        return Self;
    }

    /// <summary>
    /// Adds columns to the GROUP BY clause
    /// </summary>
    /// <param name="columnNames">The column names, optionally qualified (e.g. "u.country")</param>
    /// <returns>The updated query</returns>
    public SelectQuery GroupBy(params string[] columnNames)
    {
        foreach (var columnName in columnNames)
        {
            _groupByColumns.Add(new GroupByColumn { ColumnName = columnName });
        }
        return Self;
    }

    /// <summary>
    /// Adds SQL expressions to the GROUP BY clause (e.g. <c>SqlExpression.Func("YEAR", "created_at")</c>)
    /// </summary>
    /// <param name="expressions">The SQL expressions</param>
    /// <returns>The updated query</returns>
    public SelectQuery GroupBy(params ISqlExpression[] expressions)
    {
        foreach (var expression in expressions)
        {
            _groupByColumns.Add(new GroupByColumn { Expression = expression });
        }
        return Self;
    }

    /// <summary>
    /// Adds super-aggregate rows to the GROUP BY result: a subtotal row for each level of the grouping, from right to left, and a grand total row,
    /// with NULL in the rolled-up columns (use <see cref="Expressions.SqlExpression.Grouping(string[])"/> to tell them from real NULLs).
    /// Written by the dialect: <c>GROUP BY ROLLUP (a, b)</c> in standard SQL, <c>GROUP BY a, b WITH ROLLUP</c> in MySQL.
    /// </summary>
    /// <param name="rollup">Whether to add the super-aggregate rows</param>
    /// <returns>The updated query</returns>
    public SelectQuery WithRollup(bool rollup = true)
    {
        _groupingMode = rollup ? GroupingMode.Rollup : GroupingMode.None;
        return Self;
    }

    /// <summary>
    /// Adds super-aggregate rows for every combination of the GROUP BY columns, and a grand total row:
    /// <c>GROUP BY CUBE (a, b)</c>. Not supported by MySQL.
    /// </summary>
    /// <param name="cube">Whether to add the super-aggregate rows</param>
    /// <returns>The updated query</returns>
    public SelectQuery WithCube(bool cube = true)
    {
        _groupingMode = cube ? GroupingMode.Cube : GroupingMode.None;
        return Self;
    }

    /// <summary>
    /// Groups by each of the given sets of columns, combining the results: <c>GROUP BY GROUPING SETS ((a, b), (a), ())</c>
    /// (an empty set is the grand total). Replaces the GROUP BY columns, ROLLUP and CUBE. Not supported by MySQL.
    /// </summary>
    /// <param name="sets">The sets of column names (e.g. <c>GroupingSets(["u.country", "o.year"], ["u.country"], [])</c>)</param>
    /// <returns>The updated query</returns>
    public SelectQuery GroupingSets(params string[][] sets)
    {
        foreach (var set in sets)
        {
            _groupingSets.Add([.. set.Select(columnName => new GroupByColumn { ColumnName = columnName })]);
        }
        return Self;
    }

    /// <summary>
    /// Groups by each of the given sets of mapped columns or expressions, combining the results:
    /// <c>GROUP BY GROUPING SETS ((a, b), (a), ())</c>. Replaces the GROUP BY columns, ROLLUP and CUBE. Not supported by MySQL.
    /// </summary>
    /// <param name="sets">The sets of mapped columns or expressions</param>
    /// <returns>The updated query</returns>
    public SelectQuery GroupingSets(params ISqlExpression[][] sets)
    {
        foreach (var set in sets)
        {
            _groupingSets.Add([.. set.Select(expression => new GroupByColumn { Expression = expression })]);
        }
        return Self;
    }

    /// <summary>
    /// Creates an independent copy of the query, of the same type, to reuse a base query (e.g. with different filters or paging):
    /// changes to the copy do not change the original, and vice versa. Derived classes with their own mutable state should override it.
    /// </summary>
    /// <returns>The copy</returns>
    public SelectQuery Clone()
    {
        //copio con MemberwiseClone per mantenere il tipo concreto, poi duplico liste e predicati e condivido gli elementi, immutabili dopo l'aggiunta
        var cloneQuery = (SelectQuery)MemberwiseClone();
        cloneQuery.CopyBaseState();
        cloneQuery.CopyFilterState();
        cloneQuery._selectColumns = [.. _selectColumns];
        cloneQuery._havingPredicateCollection = CopyPredicates(_havingPredicateCollection);
        cloneQuery._orderByColumns = [.. _orderByColumns];
        cloneQuery._groupByColumns = [.. _groupByColumns];
        cloneQuery._groupingSets = [.. _groupingSets.Select(set => new List<GroupByColumn>(set))];
        cloneQuery._setOperations = [.. _setOperations];
        cloneQuery._ctes = [.. _ctes];
        return cloneQuery;
    }

    /// <summary>
    /// Adds raw expressions to the GROUP BY clause, written as-is (e.g. "YEAR(created_at)")
    /// </summary>
    /// <param name="rawGroupBys">The raw expressions</param>
    /// <returns>The updated query</returns>
    public SelectQuery GroupByRaw(params string[] rawGroupBys)
    {
        foreach (var raw in rawGroupBys)
        {
            _groupByColumns.Add(new GroupByColumn { Raw = raw });
        }
        return Self;
    }

    /// <summary>
    /// Adds a subquery to the FROM clause as a derived table
    /// </summary>
    /// <param name="query">The subquery</param>
    /// <param name="alias">The alias of the derived table, mandatory</param>
    /// <returns>The updated query</returns>
    public SelectQuery From(IQuery query, string alias)
    {
        AddSourceTable(CreateNestedTable((query, alias)));
        return Self;
    }

    /// <summary>
    /// Appends a query with UNION (duplicate rows removed). The ORDER BY and paging of this query apply to the whole result.
    /// </summary>
    /// <param name="query">The query to append, written in parentheses</param>
    /// <returns>The updated query</returns>
    public SelectQuery Union(IQuery query) => AddSetOperation(SetOperation.Union, query, all: false);

    /// <summary>
    /// Appends a query with UNION ALL (duplicate rows kept). The ORDER BY and paging of this query apply to the whole result.
    /// </summary>
    /// <param name="query">The query to append, written in parentheses</param>
    /// <returns>The updated query</returns>
    public SelectQuery UnionAll(IQuery query) => AddSetOperation(SetOperation.Union, query, all: true);

    /// <summary>
    /// Appends a query with INTERSECT: only the rows returned by both queries, duplicates removed (MySQL 8.0.31).
    /// As in SQL, INTERSECT is evaluated before UNION and EXCEPT: for another order, nest the queries.
    /// </summary>
    /// <param name="query">The query to append, written in parentheses</param>
    /// <returns>The updated query</returns>
    public SelectQuery Intersect(IQuery query) => AddSetOperation(SetOperation.Intersect, query, all: false);

    /// <summary>
    /// Appends a query with INTERSECT ALL: only the rows returned by both queries, duplicates kept (MySQL 8.0.31)
    /// </summary>
    /// <param name="query">The query to append, written in parentheses</param>
    /// <returns>The updated query</returns>
    public SelectQuery IntersectAll(IQuery query) => AddSetOperation(SetOperation.Intersect, query, all: true);

    /// <summary>
    /// Appends a query with EXCEPT: the rows of the previous queries that the appended one does not return, duplicates removed (MySQL 8.0.31).
    /// UNION and EXCEPT are evaluated left to right, after INTERSECT.
    /// </summary>
    /// <param name="query">The query to append, written in parentheses</param>
    /// <returns>The updated query</returns>
    public SelectQuery Except(IQuery query) => AddSetOperation(SetOperation.Except, query, all: false);

    /// <summary>
    /// Appends a query with EXCEPT ALL: like EXCEPT, but duplicates are kept (MySQL 8.0.31)
    /// </summary>
    /// <param name="query">The query to append, written in parentheses</param>
    /// <returns>The updated query</returns>
    public SelectQuery ExceptAll(IQuery query) => AddSetOperation(SetOperation.Except, query, all: true);

    /// <summary>
    /// Adds a query combined with a set operation
    /// </summary>
    private SelectQuery AddSetOperation(SetOperation operation, IQuery query, bool all)
    {
        ArgumentNullException.ThrowIfNull(query);
        _setOperations.Add((operation, query, all));
        return Self;
    }

    /// <summary>
    /// Locks the selected rows exclusively until the end of the transaction (FOR UPDATE)
    /// </summary>
    /// <param name="wait">The behavior when the rows are already locked</param>
    /// <returns>The updated query</returns>
    public SelectQuery ForUpdate(LockWait wait = LockWait.Wait)
    {
        _lock = new RowLock(LockMode.Update, wait);
        return Self;
    }

    /// <summary>
    /// Locks the selected rows in shared mode until the end of the transaction (FOR SHARE / LOCK IN SHARE MODE)
    /// </summary>
    /// <param name="wait">The behavior when the rows are already locked</param>
    /// <returns>The updated query</returns>
    public SelectQuery ForShare(LockWait wait = LockWait.Wait)
    {
        _lock = new RowLock(LockMode.Share, wait);
        return Self;
    }

    /// <summary>
    /// Adds a common table expression to the WITH clause; reference it by name (e.g. <c>From("name")</c>)
    /// </summary>
    /// <param name="name">The name of the CTE</param>
    /// <param name="query">The query defining the CTE</param>
    /// <param name="columnNames">The optional column names of the CTE</param>
    /// <returns>The updated query</returns>
    public SelectQuery With(string name, IQuery query, params string[] columnNames)
    {
        if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("A common table expression must have a name", nameof(name));
        _ctes.Add(new CommonTableExpression(name, query, columnNames));
        return Self;
    }

    /// <summary>
    /// Adds a recursive common table expression to the WITH clause (the whole clause becomes WITH RECURSIVE where the dialect requires it).
    /// The query usually is a UNION ALL of an anchor query and a query referencing the CTE by name.
    /// </summary>
    /// <param name="name">The name of the CTE</param>
    /// <param name="query">The query defining the CTE</param>
    /// <param name="columnNames">The optional column names of the CTE</param>
    /// <returns>The updated query</returns>
    public SelectQuery WithRecursive(string name, IQuery query, params string[] columnNames)
    {
        _recursiveCtes = true;
        return With(name, query, columnNames);
    }

    /// <summary>
    /// Adds a column to the ORDER BY clause
    /// </summary>
    /// <param name="columnName">The column name, optionally qualified (e.g. "u.name")</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>The updated query</returns>
    public SelectQuery OrderBy(string columnName, SortDirection direction = SortDirection.Ascending)
    {
        _orderByColumns.Add(new OrderByColumn { ColumnName = columnName, Direction = direction });
        return Self;
    }

    /// <summary>
    /// Adds an SQL expression to the ORDER BY clause (e.g. <c>SqlExpression.Count()</c>)
    /// </summary>
    /// <param name="expression">The SQL expression</param>
    /// <param name="direction">The sort direction</param>
    /// <returns>The updated query</returns>
    public SelectQuery OrderBy(ISqlExpression expression, SortDirection direction = SortDirection.Ascending)
    {
        _orderByColumns.Add(new OrderByColumn { Expression = expression, Direction = direction });
        return Self;
    }

    /// <summary>
    /// Adds raw expressions to the ORDER BY clause, written as-is (e.g. "FIELD(status, 'a', 'b') DESC")
    /// </summary>
    /// <param name="rawOrderBys">The raw expressions</param>
    /// <returns>The updated query</returns>
    public SelectQuery OrderByRaw(params string[] rawOrderBys)
    {
        foreach (var raw in rawOrderBys)
        {
            _orderByColumns.Add(new OrderByColumn { Raw = raw });
        }
        return Self;
    }

    /// <summary>
    /// Sets the maximum number of rows to return. The paging syntax is chosen by the SQL dialect.
    /// </summary>
    /// <param name="limit">The maximum number of rows, or null for no limit</param>
    /// <returns>The updated query</returns>
    public SelectQuery Limit(long? limit)
    {
        if (limit < 0) throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit cannot be negative");
        _limit = limit;
        return Self;
    }

    /// <summary>
    /// Sets the number of rows to skip. The paging syntax is chosen by the SQL dialect.
    /// </summary>
    /// <param name="offset">The number of rows to skip, or null for none</param>
    /// <returns>The updated query</returns>
    public SelectQuery Offset(long? offset)
    {
        if (offset < 0) throw new ArgumentOutOfRangeException(nameof(offset), offset, "Offset cannot be negative");
        _offset = offset;
        return Self;
    }

    /// <summary>
    /// Adds columns to select, by name (e.g. <c>Select("o.id", "o.total")</c>); to give them an alias, pass them with it (<c>Select(("o.total", "amount"))</c>)
    /// </summary>
    /// <param name="columnNames">The column names, optionally qualified</param>
    /// <returns>The updated query</returns>
    public SelectQuery Select(params string[] columnNames)
    {
        foreach (string columnName in columnNames)
        {
            _selectColumns.Add(new SelectColumn { ColumnType = SelectColumnType.Column, ColumnName = columnName });
        }
        return Self;
    }

    /// <summary>
    /// Adds columns to select by name, each with an optional alias (e.g. <c>Select(("o.id", null), ("o.total", "amount"))</c>)
    /// </summary>
    /// <param name="columns">The column names, optionally qualified, each with its alias or null</param>
    /// <returns>The updated query</returns>
    public SelectQuery Select(params (string ColumnName, string? Alias)[] columns)
    {
        foreach ((string columnName, string? alias) in columns)
        {
            _selectColumns.Add(new SelectColumn { ColumnType = SelectColumnType.Column, ColumnName = columnName, Alias = alias });
        }
        return Self;
    }

    /// <summary>
    /// Adds mapped columns and expressions to select (e.g. <c>Select(o.Id, o.Total.As("amount"), SqlExpression.Sum(o.Total).As("total"))</c>),
    /// each with the alias given by <c>As</c>, if any; a value is selected as <c>SqlExpression.Value(42).As("answer")</c>, a subquery as <c>SqlExpression.Value(query)</c>
    /// </summary>
    /// <param name="expressions">The mapped columns and expressions</param>
    /// <returns>The updated query</returns>
    public SelectQuery Select(params ISqlExpression[] expressions)
    {
        foreach (ISqlExpression expression in expressions)
        {
            //tengo l'espressione e l'alias separati, così le altre parti della query vedono l'espressione e non il suo involucro
            _selectColumns.Add(expression is AliasedExpression aliased
                ? new SelectColumn { ColumnType = SelectColumnType.Expression, Expression = aliased.Expression, Alias = aliased.Alias }
                : new SelectColumn { ColumnType = SelectColumnType.Expression, Expression = expression });
        }
        return Self;
    }

    /// <summary>
    /// Selects all columns in the query, optionally restricting to a specific table
    /// </summary>
    /// <param name="tableNameOrTableAlias">The optional table name or alias to use</param>
    public SelectQuery SelectAllColumns(string? tableNameOrTableAlias = null)
    {
        _selectColumns.Add(new SelectColumn
        {
            ColumnType = SelectColumnType.AllColumns,
            TableNameOrAlias = String.IsNullOrWhiteSpace(tableNameOrTableAlias) ? null : tableNameOrTableAlias
        });
        return Self;
    }

    /// <summary>
    /// Selects all columns in the query from a specific table
    /// </summary>
    /// <param name="table">The mapped table whose columns are selected; its alias (or name) qualifies the asterisk</param>
    /// <returns>The updated query</returns>
    public SelectQuery SelectAllColumns(TableMapBase table)
    {
        _selectColumns.Add(new SelectColumn
        {
            ColumnType = SelectColumnType.AllColumns,
            TableMap = table
        });
        return Self;
    }

    /// <summary>
    /// Specifies raw select expressions to include in the query
    /// </summary>
    /// <param name="rawSelects">The raw select expressions to include</param>
    public SelectQuery SelectRaw(params string[] rawSelects)
    {
        for (int i = 0; i < rawSelects.Length; i++)
        {
            _selectColumns.Add(new SelectColumn
            {
                ColumnType = SelectColumnType.Raw,
                Raw = rawSelects[i]
            });
        }
        return Self;
    }

    /// <summary>
    /// Sets the condition of the HAVING clause: a second call replaces the first, and an empty condition removes it. To join conditions, build the one you want
    /// (e.g. <c>new PredicateCollection().Add(a).AddAnd(b)</c>) and pass it once. The query keeps the collection passed, not a copy: <see cref="GetHaving"/> returns that object,
    /// so adding to it changes the condition passed, and the conditions added later are written too
    /// </summary>
    /// <param name="predicateCollection">The condition</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentNullException">Thrown when the condition is null</exception>
    public SelectQuery Having(PredicateCollection predicateCollection)
    {
        ArgumentNullException.ThrowIfNull(predicateCollection);
        _havingPredicateCollection = predicateCollection;
        return Self;
    }

    /// <summary>
    /// Sets the condition of the HAVING clause without leaving the chain: the function receives the current condition, to add to it with its methods
    /// (e.g. <c>Having(h => h.AddComparison(SqlExpression.Count(), 5, Operator.GreaterThan))</c>), and returns the condition to use
    /// </summary>
    /// <param name="addConditions">Receives the current condition, the one returned by <see cref="GetHaving"/>, and returns the condition to use</param>
    /// <returns>The updated query</returns>
    /// <exception cref="ArgumentNullException">Thrown when the function is null</exception>
    public SelectQuery Having(Func<PredicateCollection, PredicateCollection> addConditions)
    {
        ArgumentNullException.ThrowIfNull(addConditions);
        _havingPredicateCollection = addConditions(_havingPredicateCollection);
        return Self;
    }
}
