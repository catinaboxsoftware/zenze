using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;

namespace Zenze.Ado;

/// <summary>
/// Builds the functions that map the rows of a reader onto objects: each column is read by the property or the constructor parameter with its name
/// (or the one given by <see cref="ZenzeColumnNameAttribute"/>), converting the value to the type of the member, and the columns that match nothing are ignored
/// </summary>
internal static class RowMapper
{
    /// <summary>
    /// Holds the method that tells whether a column is NULL
    /// </summary>
    private static readonly MethodInfo _isDbNull = GetMethod(typeof(DbDataReader), nameof(DbDataReader.IsDBNull), typeof(int));

    /// <summary>
    /// Holds the method that reads a column as an object
    /// </summary>
    private static readonly MethodInfo _getValue = GetMethod(typeof(DbDataReader), nameof(DbDataReader.GetValue), typeof(int));

    /// <summary>
    /// Holds the method that reads a column as a string
    /// </summary>
    private static readonly MethodInfo _getString = GetMethod(typeof(DbDataReader), nameof(DbDataReader.GetString), typeof(int));

    /// <summary>
    /// Holds the method that reads a column as a date and time
    /// </summary>
    private static readonly MethodInfo _getDateTime = GetMethod(typeof(DbDataReader), nameof(DbDataReader.GetDateTime), typeof(int));

    /// <summary>
    /// Holds the generic method that reads a column as the type the driver gives it
    /// </summary>
    private static readonly MethodInfo _getFieldValue = typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetFieldValue), 1, [typeof(int)]) ?? throw new InvalidOperationException("DbDataReader.GetFieldValue is missing");

    /// <summary>
    /// Holds the method that converts an object to a type with the rules of <see cref="IConvertible"/>
    /// </summary>
    private static readonly MethodInfo _changeType = GetMethod(typeof(Convert), nameof(Convert.ChangeType), typeof(object), typeof(Type), typeof(IFormatProvider));

    /// <summary>
    /// Holds the method that converts an object to text
    /// </summary>
    private static readonly MethodInfo _toString = GetMethod(typeof(Convert), nameof(Convert.ToString), typeof(object), typeof(IFormatProvider));

    /// <summary>
    /// Holds the method that converts an object to a boolean
    /// </summary>
    private static readonly MethodInfo _toBoolean = GetMethod(typeof(Convert), nameof(Convert.ToBoolean), typeof(object));

    /// <summary>
    /// Holds the method that reads an enumeration from its name
    /// </summary>
    private static readonly MethodInfo _enumParse = GetMethod(typeof(Enum), nameof(Enum.Parse), typeof(Type), typeof(string), typeof(bool));

    /// <summary>
    /// Holds the method that makes an enumeration from its number
    /// </summary>
    private static readonly MethodInfo _enumToObject = GetMethod(typeof(Enum), nameof(Enum.ToObject), typeof(Type), typeof(object));

    /// <summary>
    /// Holds the method that reads a GUID from text
    /// </summary>
    private static readonly MethodInfo _guidParse = GetMethod(typeof(Guid), nameof(Guid.Parse), typeof(string));

    /// <summary>
    /// Holds the method that reads a date from a date and time
    /// </summary>
    private static readonly MethodInfo _dateOnlyFromDateTime = GetMethod(typeof(DateOnly), nameof(DateOnly.FromDateTime), typeof(DateTime));

    /// <summary>
    /// Holds the method that reads a time from a date and time
    /// </summary>
    private static readonly MethodInfo _timeOnlyFromDateTime = GetMethod(typeof(TimeOnly), nameof(TimeOnly.FromDateTime), typeof(DateTime));

    /// <summary>
    /// Holds the method that reads a time from a time span
    /// </summary>
    private static readonly MethodInfo _timeOnlyFromTimeSpan = GetMethod(typeof(TimeOnly), nameof(TimeOnly.FromTimeSpan), typeof(TimeSpan));

    /// <summary>
    /// Holds the integer types, that convert to one another by a checked conversion without boxing and fail with an overflow when the value does not fit
    /// </summary>
    private static readonly HashSet<Type> _integerTypes = [typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong)];

    /// <summary>
    /// Builds the function that maps the current row of a reader, and the rows with the same columns, onto objects of a type
    /// </summary>
    /// <typeparam name="TRow">The type of the objects: a class or a record with a public constructor, or a simple type read from the first column</typeparam>
    /// <param name="reader">The reader, that gives the names and the types of the columns</param>
    /// <returns>The function that reads the current row of a reader with the same columns</returns>
    /// <exception cref="InvalidOperationException">Thrown when the type has no public constructor, two members read the same column, or no column matches a member</exception>
    internal static Func<DbDataReader, TRow> Build<TRow>(DbDataReader reader)
    {
        Type type = typeof(TRow);
        ParameterExpression readerParameter = Expression.Parameter(typeof(DbDataReader), "reader");
        Type underlying = Nullable.GetUnderlyingType(type) ?? type;
        bool isSimple = underlying.IsPrimitive || underlying.IsEnum || underlying == typeof(string) || underlying == typeof(decimal) || underlying == typeof(DateTime) || underlying == typeof(DateTimeOffset)
            || underlying == typeof(TimeSpan) || underlying == typeof(Guid) || underlying == typeof(DateOnly) || underlying == typeof(TimeOnly) || underlying == typeof(byte[]);
        if (isSimple)
        {
            if (reader.FieldCount == 0)
            {
                throw new InvalidOperationException($"The result has no column to read as {type.Name}");
            }
            return Expression.Lambda<Func<DbDataReader, TRow>>(ReadColumn(readerParameter, 0, reader.GetFieldType(0), type), readerParameter).Compile();
        }

        //scelgo il costruttore senza parametri se c'è, altrimenti quello con più parametri, come il costruttore primario di un record, rifiutando i tipi astratti e i pari merito
        if (type.IsAbstract || type.IsInterface)
        {
            throw new InvalidOperationException($"{type.Name} is abstract, so the rows cannot be mapped onto it");
        }
        ConstructorInfo[] constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        ConstructorInfo? constructor = constructors.FirstOrDefault(candidate => candidate.GetParameters().Length == 0);
        if (constructor == null && constructors.Length > 0)
        {
            int most = constructors.Max(candidate => candidate.GetParameters().Length);
            ConstructorInfo[] longest = [.. constructors.Where(candidate => candidate.GetParameters().Length == most)];
            if (longest.Length > 1)
            {
                throw new InvalidOperationException($"{type.Name} has more than one public constructor with {most} parameters, so the rows cannot be mapped onto it");
            }
            constructor = longest[0];
        }
        if (constructor == null && !type.IsValueType)
        {
            throw new InvalidOperationException($"{type.Name} has no public constructor, so the rows cannot be mapped onto it");
        }
        ParameterInfo[] parameters = constructor?.GetParameters() ?? [];

        //raccolgo per nome i parametri del costruttore e le proprietà con il setter pubblico, e un membro con l'attributo si chiama come l'attributo
        Dictionary<string, ParameterInfo> parametersByName = [];
        foreach (ParameterInfo parameter in parameters)
        {
            AddTarget(parametersByName, GetKey(parameter.GetCustomAttribute<ZenzeColumnNameAttribute>()?.Name ?? parameter.Name ?? string.Empty), parameter, type);
        }
        Dictionary<string, PropertyInfo> propertiesByName = [];
        HashSet<string> parameterNames = [.. parameters.Select(parameter => parameter.Name ?? string.Empty)];
        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            //una proprietà con lo stesso nome di un parametro del costruttore è già riempita dal costruttore, come nel record, e non la leggo una seconda volta, a meno che non abbia un attributo suo
            bool isFilledByConstructor = parameterNames.Contains(property.Name, StringComparer.OrdinalIgnoreCase) && property.GetCustomAttribute<ZenzeColumnNameAttribute>() == null;
            if (property.SetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0 && !isFilledByConstructor)
            {
                AddTarget(propertiesByName, GetKey(property.GetCustomAttribute<ZenzeColumnNameAttribute>()?.Name ?? property.Name), property, type);
            }
        }

        //leggo ogni colonna con il parametro o la proprietà che porta il suo nome, il parametro prima della proprietà, e salto le colonne senza un membro
        Dictionary<ParameterInfo, Expression> constructorValues = [];
        List<MemberBinding> bindings = [];
        HashSet<PropertyInfo> boundProperties = [];
        HashSet<string> readKeys = [];
        for (int ordinal = 0; ordinal < reader.FieldCount; ordinal++)
        {
            //se due colonne hanno lo stesso nome vale la prima
            string key = GetKey(reader.GetName(ordinal));
            if (!readKeys.Add(key))
            {
                continue;
            }
            if (parametersByName.TryGetValue(key, out ParameterInfo? matchedParameter) && !constructorValues.ContainsKey(matchedParameter))
            {
                constructorValues[matchedParameter] = ReadColumn(readerParameter, ordinal, reader.GetFieldType(ordinal), matchedParameter.ParameterType);
            }
            else if (propertiesByName.TryGetValue(key, out PropertyInfo? matchedProperty) && boundProperties.Add(matchedProperty))
            {
                bindings.Add(Expression.Bind(matchedProperty, ReadColumn(readerParameter, ordinal, reader.GetFieldType(ordinal), matchedProperty.PropertyType)));
            }
        }
        if (constructorValues.Count + bindings.Count == 0)
        {
            string columns = string.Join(", ", Enumerable.Range(0, reader.FieldCount).Select(reader.GetName));
            throw new InvalidOperationException($"No column of the result ({columns}) matches a member of {type.Name}");
        }

        //costruisco l'oggetto con i parametri letti, il valore dichiarato per gli altri, e poi imposto le proprietà lette
        Expression[] arguments = [.. parameters.Select(parameter => constructorValues.TryGetValue(parameter, out Expression? value) ? value : parameter.HasDefaultValue && parameter.DefaultValue != null ? Expression.Convert(Expression.Constant(parameter.DefaultValue), parameter.ParameterType) : Expression.Default(parameter.ParameterType))];
        NewExpression creation = constructor == null ? Expression.New(type) : Expression.New(constructor, arguments);
        Expression body = bindings.Count == 0 ? creation : Expression.MemberInit(creation, bindings);
        return Expression.Lambda<Func<DbDataReader, TRow>>(body, readerParameter).Compile();
    }

    /// <summary>
    /// Gets a public method of a type with the given parameter types
    /// </summary>
    /// <param name="type">The type that declares the method</param>
    /// <param name="name">The name of the method</param>
    /// <param name="parameterTypes">The types of the parameters</param>
    /// <returns>The method</returns>
    /// <exception cref="InvalidOperationException">Thrown when the method does not exist</exception>
    private static MethodInfo GetMethod(Type type, string name, params Type[] parameterTypes) => type.GetMethod(name, parameterTypes) ?? throw new InvalidOperationException($"{type.Name}.{name} is missing");

    /// <summary>
    /// Gets the name that a column and a member are compared by: lower case, without underscores
    /// </summary>
    /// <param name="name">The name of the column or of the member</param>
    /// <returns>The name to compare</returns>
    private static string GetKey(string name) => name.Replace("_", string.Empty).ToLowerInvariant();

    /// <summary>
    /// Adds a member to the members of a type by name, refusing two members that read the same column
    /// </summary>
    /// <typeparam name="TTarget">The kind of member</typeparam>
    /// <param name="targets">The members found so far</param>
    /// <param name="key">The name the member is compared by</param>
    /// <param name="target">The member</param>
    /// <param name="type">The row type, for the message</param>
    /// <exception cref="InvalidOperationException">Thrown when another member has the same name</exception>
    private static void AddTarget<TTarget>(Dictionary<string, TTarget> targets, string key, TTarget target, Type type) where TTarget : notnull
    {
        if (!targets.TryAdd(key, target))
        {
            object existing = targets[key];
            object added = target;
            string first = existing switch { ParameterInfo parameter => parameter.Name ?? key, MemberInfo member => member.Name, _ => key };
            string second = added switch { ParameterInfo parameter => parameter.Name ?? key, MemberInfo member => member.Name, _ => key };
            throw new InvalidOperationException($"Two members of {type.Name} read the column '{key}' ({first} and {second}): name one of them with {nameof(ZenzeColumnNameAttribute)}");
        }
    }

    /// <summary>
    /// Builds the expression that reads a column as the type of a member, converting the value when the driver gives another type
    /// and giving the default of the type when the column is NULL
    /// </summary>
    /// <param name="reader">The expression of the reader</param>
    /// <param name="ordinal">The position of the column</param>
    /// <param name="fieldType">The type the driver gives the column</param>
    /// <param name="targetType">The type of the member</param>
    /// <returns>The expression of the value</returns>
    private static Expression ReadColumn(Expression reader, int ordinal, Type fieldType, Type targetType)
    {
        Type type = Nullable.GetUnderlyingType(targetType) ?? targetType;
        Expression position = Expression.Constant(ordinal);
        Expression typeConstant = Expression.Constant(type, typeof(Type));
        Expression cultureConstant = Expression.Constant(CultureInfo.InvariantCulture, typeof(IFormatProvider));

        //leggo il valore, che non è nullo, come il tipo del membro, senza conversioni se il driver lo dà già di quel tipo
        Expression read;
        if (type == fieldType)
        {
            read = Expression.Call(reader, _getFieldValue.MakeGenericMethod(type), position);
        }
        else if (type.IsEnum)
        {
            Expression enumValue = fieldType == typeof(string)
                ? Expression.Call(_enumParse, typeConstant, Expression.Call(reader, _getString, position), Expression.Constant(true))
                : Expression.Call(_enumToObject, typeConstant, Expression.Call(reader, _getValue, position));
            read = Expression.Convert(enumValue, type);
        }
        else if (type == typeof(DateOnly) && fieldType == typeof(DateTime))
        {
            read = Expression.Call(_dateOnlyFromDateTime, Expression.Call(reader, _getDateTime, position));
        }
        else if (type == typeof(TimeOnly) && fieldType == typeof(DateTime))
        {
            read = Expression.Call(_timeOnlyFromDateTime, Expression.Call(reader, _getDateTime, position));
        }
        else if (type == typeof(TimeOnly) && fieldType == typeof(TimeSpan))
        {
            read = Expression.Call(_timeOnlyFromTimeSpan, Expression.Call(reader, _getFieldValue.MakeGenericMethod(typeof(TimeSpan)), position));
        }
        else if (type == typeof(DateTimeOffset) && fieldType == typeof(DateTime))
        {
            read = Expression.New(typeof(DateTimeOffset).GetConstructor([typeof(DateTime)]) ?? throw new InvalidOperationException("DateTimeOffset(DateTime) is missing"), Expression.Call(reader, _getDateTime, position));
        }
        else if (type == typeof(Guid) && fieldType == typeof(string))
        {
            read = Expression.Call(_guidParse, Expression.Call(reader, _getString, position));
        }
        else if (type == typeof(Guid) && fieldType == typeof(byte[]))
        {
            read = Expression.New(typeof(Guid).GetConstructor([typeof(byte[])]) ?? throw new InvalidOperationException("Guid(byte[]) is missing"), Expression.Call(reader, _getFieldValue.MakeGenericMethod(typeof(byte[])), position));
        }
        else if (type == typeof(string))
        {
            read = Expression.Call(_toString, Expression.Call(reader, _getValue, position), cultureConstant);
        }
        else if (type == typeof(bool))
        {
            read = Expression.Call(_toBoolean, Expression.Call(reader, _getValue, position));
        }
        else if (_integerTypes.Contains(type) && _integerTypes.Contains(fieldType))
        {
            //tra interi converto senza boxing e con il controllo, così un valore troppo grande dà un errore di overflow invece di un numero sbagliato
            read = Expression.ConvertChecked(Expression.Call(reader, _getFieldValue.MakeGenericMethod(fieldType), position), type);
        }
        else if (typeof(IConvertible).IsAssignableFrom(type))
        {
            read = Expression.Convert(Expression.Call(_changeType, Expression.Call(reader, _getValue, position), typeConstant, cultureConstant), type);
        }
        else
        {
            read = Expression.Call(reader, _getFieldValue.MakeGenericMethod(type), position);
        }
        return Expression.Condition(Expression.Call(reader, _isDbNull, position), Expression.Default(targetType), Expression.Convert(read, targetType));
    }
}

/// <summary>
/// Keeps the mapper of each shape of result for a row type: a shape is the names and the types of the columns, and the same query gives the same one,
/// so the mapper is built once, on the first reader, and then found by comparing the columns of the next ones
/// </summary>
/// <typeparam name="TRow">The type of the objects</typeparam>
internal static class RowMapper<TRow>
{
    /// <summary>
    /// Holds the most shapes kept for a row type, so that a type read with many different queries does not grow the cache without limit
    /// </summary>
    private const int MAX_SHAPES = 64;

    /// <summary>
    /// Holds the lock that serializes the changes to the shapes kept
    /// </summary>
    private static readonly Lock _lock = new();

    /// <summary>
    /// Holds the shapes kept, replaced as a whole when one is added, so that a reader never sees a list that changes
    /// </summary>
    private static Shape[] _shapes = [];

    /// <summary>
    /// Gets the function that maps the current row of a reader onto objects of the row type, building it the first time the columns of the reader are seen
    /// </summary>
    /// <param name="reader">The reader</param>
    /// <returns>The function that reads the current row</returns>
    internal static Func<DbDataReader, TRow> Get(DbDataReader reader)
    {
        foreach (Shape shape in Volatile.Read(ref _shapes))
        {
            if (shape.Matches(reader))
            {
                return shape.Read;
            }
        }
        string[] names = new string[reader.FieldCount];
        Type[] types = new Type[reader.FieldCount];
        for (int ordinal = 0; ordinal < names.Length; ordinal++)
        {
            names[ordinal] = reader.GetName(ordinal);
            types[ordinal] = reader.GetFieldType(ordinal);
        }
        Shape created = new(names, types, RowMapper.Build<TRow>(reader));

        //aggiungo la forma in una copia dell'elenco, tenendo le ultime se sono troppe
        lock (_lock)
        {
            //se un altro thread ha già aggiunto la stessa forma uso la sua, senza metterla due volte
            Shape[] current = _shapes;
            foreach (Shape existing in current)
            {
                if (existing.Matches(reader))
                {
                    return existing.Read;
                }
            }
            int kept = Math.Min(current.Length, MAX_SHAPES - 1);
            Shape[] next = new Shape[kept + 1];
            Array.Copy(current, current.Length - kept, next, 0, kept);
            next[kept] = created;
            Volatile.Write(ref _shapes, next);
        }
        return created.Read;
    }

    /// <summary>
    /// Holds the names and the types of the columns of a result and the function that maps its rows
    /// </summary>
    /// <param name="names">The names of the columns, in order</param>
    /// <param name="types">The types of the columns, in order</param>
    /// <param name="read">The function that maps the current row</param>
    private sealed class Shape(string[] names, Type[] types, Func<DbDataReader, TRow> read)
    {
        /// <summary>
        /// Gets the function that maps the current row
        /// </summary>
        internal Func<DbDataReader, TRow> Read { get; } = read;

        /// <summary>
        /// Tells whether a reader has the columns of this shape, with the same names and types in the same order
        /// </summary>
        /// <param name="reader">The reader</param>
        /// <returns>True when the columns are the same</returns>
        internal bool Matches(DbDataReader reader)
        {
            if (reader.FieldCount != names.Length)
            {
                return false;
            }
            for (int ordinal = 0; ordinal < names.Length; ordinal++)
            {
                if (!string.Equals(reader.GetName(ordinal), names[ordinal], StringComparison.Ordinal) || reader.GetFieldType(ordinal) != types[ordinal])
                {
                    return false;
                }
            }
            return true;
        }
    }
}
