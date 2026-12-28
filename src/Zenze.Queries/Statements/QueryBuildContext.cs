using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Zenze.Ado;
using Zenze.Queries.Dialects;
using Zenze.Queries.Modifiers;

namespace Zenze.Queries.Statements;

/// <summary>
/// Holds the state of a single query build: the SQL dialect, the SQL text being written and the parameters collected so far.
/// Nested queries and predicate collections are written into the same context, so parameter names never collide.
/// </summary>
/// <param name="dialect">The SQL dialect used to wrap identifiers, format values and name parameters</param>
public sealed class QueryBuildContext(SqlDialectBase dialect)
{
    /// <summary>
    /// Holds the index of the next parameter name to try
    /// </summary>
    private int _parameterIndex = 0;

    /// <summary>
    /// Gets the SQL dialect used for this build
    /// </summary>
    public SqlDialectBase Dialect { get; } = dialect ?? throw new ArgumentNullException(nameof(dialect));

    /// <summary>
    /// Holds the most capacity of a text builder kept for the next build, so that one very long query does not keep its memory for good
    /// </summary>
    private const int MAX_KEPT_CAPACITY = 4096;

    /// <summary>
    /// Holds the text builder of the last build on this thread, kept to be used again
    /// </summary>
    [ThreadStatic]
    private static StringBuilder? _keptBuilder;

    /// <summary>
    /// Gets the SQL text being built
    /// </summary>
    public StringBuilder Sql { get; } = Interlocked.Exchange(ref _keptBuilder, null) ?? new StringBuilder(256);

    /// <summary>
    /// Gets the parameters collected during the build
    /// </summary>
    public Dictionary<string, object?> Parameters { get; } = [];

    /// <summary>
    /// Gets or sets the row lock of the SELECT whose tables are being written, for the dialects that write it on each table, or null for none
    /// </summary>
    internal RowLock? TableLock { get; set; }

    /// <summary>
    /// Gets or sets whether the query being written is inside another one, for the dialects that do not accept every clause there
    /// </summary>
    internal bool IsNested { get; set; }

    /// <summary>
    /// Holds the parameters already added for simple values, so that equal values share a parameter, created with the first one
    /// </summary>
    private Dictionary<object, string>? _sharedParameters;

    /// <summary>
    /// Adds a value as a parameter and returns its name, to be written in the SQL text in place of the value.
    /// Equal simple values (strings, numbers, booleans, dates and times, GUIDs, enums) of the same type share a parameter,
    /// so the same expression is written with the same text wherever it appears (e.g. a CASE in both SELECT and GROUP BY).
    /// With server-side prepared statements, MySQL turns each parameter into a positional "?" and no longer sees the two expressions
    /// as equal: there, group and order by the select alias instead (e.g. <c>GroupBy("s")</c>), which MySQL allows.
    /// NULL gets a parameter each time, since a database such as PostgreSQL deduces the type of a parameter from where it is used, and one NULL
    /// shared by columns of different types would fail; where the dialect asks for it (<see cref="SqlDialectBase.WritesNullAsLiteral"/>) it is written as <c>NULL</c>, without a parameter.
    /// </summary>
    /// <param name="value">The value to parametrize</param>
    /// <returns>The text to write in place of the value: the parameter name (e.g. "@p0"), or <c>NULL</c> where the dialect writes it without a parameter</returns>
    public string AddParameter(object? value)
    {
        value = Dialect.ToParameterValue(value);
        if (value is null or DBNull && Dialect.WritesNullAsLiteral) return "NULL";

        //riuso il parametro di un valore uguale già aggiunto
        object? key = GetSharingKey(value);
        if (key != null && _sharedParameters != null && _sharedParameters.TryGetValue(key, out string? shared)) return shared;

        //salto i nomi già usati da altri parametri
        string name;
        do
        {
            name = Dialect.GetParameterName(_parameterIndex++);
        } while (Parameters.ContainsKey(name));

        Parameters[name] = value;
        if (key != null)
        {
            _sharedParameters ??= [];
            _sharedParameters[key] = name;
        }
        return name;
    }

    /// <summary>
    /// Gets the key by which equal values share a parameter, with the type and the parts that Equals ignores (kind, offset, scale)
    /// </summary>
    /// <param name="value">The converted value</param>
    /// <returns>The key, or null for a value that is not shared</returns>
    private static object? GetSharingKey(object? value) => value switch
    {
        null or DBNull => null,
        DateTime dt => (typeof(DateTime), dt.Ticks, dt.Kind),
        DateTimeOffset dto => (typeof(DateTimeOffset), dto.Ticks, dto.Offset),
        decimal d => (typeof(decimal), d.ToString(CultureInfo.InvariantCulture)),
        string or char or bool or Guid or DateOnly or TimeOnly or TimeSpan or Enum
            or sbyte or byte or short or ushort or int or uint or long or ulong or float or double => (value.GetType(), value),
        DbParameterValue typed => GetSharingKey(typed.Value) is { } valueKey ? (typed with { Value = null }, valueKey) : null,
        _ => null
    };

    /// <summary>
    /// Adds parameters with explicit names, such as those referenced by raw query parts
    /// </summary>
    /// <param name="parameters">The parameters to add</param>
    /// <exception cref="InvalidOperationException">Thrown when a parameter with the same name but a different value already exists</exception>
    public void AddParameters(IEnumerable<KeyValuePair<string, object?>> parameters)
    {
        foreach (var (name, value) in parameters)
        {
            object? converted = Dialect.ToParameterValue(value);
            if (Parameters.TryGetValue(name, out var existing) && !Equals(existing, converted)) throw new InvalidOperationException($"Parameter {name} is defined more than once with different values");
            Parameters[name] = converted;
        }
    }

    /// <summary>
    /// Gets the text of the query and keeps the text builder for the next build on the thread, unless it grew too much
    /// </summary>
    /// <returns>The SQL text</returns>
    internal string ToSql()
    {
        string sql = Sql.ToString();
        if (Sql.Capacity <= MAX_KEPT_CAPACITY)
        {
            Sql.Clear();
            _keptBuilder = Sql;
        }
        return sql;
    }
}
