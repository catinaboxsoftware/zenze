using System.Collections.Generic;
using Zenze.Queries.Dialects;

namespace Zenze.Queries.Mapping;

/// <summary>
/// Represents a mapping of a table in the database, including its name and columns. As you can have multiple mappings for the same table (e.g. in different queries), the table map also includes an optional alias to distinguish between them.
/// It stays an interface, unlike <see cref="ColumnMap"/>, because <see cref="TableMapBase"/> implements it explicitly: a generated map has a property for each column, and a column called <c>name</c> or <c>schema</c> must not clash with the members of the map
/// </summary>
public interface ITableMap : IQueryStub
{
    /// <summary>
    /// Gets the name of the table in the database
    /// </summary>
    string Name { get; }
    /// <summary>
    /// Gets the schema of the table (on MySQL and MariaDB, its database), or null to use the default one of the connection
    /// </summary>
    string? Schema { get; }
    /// <summary>
    /// Gets the alias of the table, if any. The alias belongs to the instance and cannot be overridden in a query:
    /// to use the same table with different aliases (e.g. in a self-join), create one instance per alias.
    /// Mapped columns read it through <see cref="ColumnMap.OwningTable"/>.
    /// </summary>
    string? Alias { get; }
    /// <summary>
    /// Gets the collection of column mappings for this table
    /// </summary>
    IEnumerable<ColumnMap> Columns { get; }
    /// <summary>
    /// Gets the columns of the primary key, in order
    /// </summary>
    IReadOnlyList<ColumnMap> PrimaryKey { get; }
    /// <summary>
    /// Gets whether the table has triggers, for the databases where they change how its rows are read back and counted (SQL Server); false for a map that does not say
    /// </summary>
    bool HasTriggers => false;

    /// <summary>
    /// Gets the full table name, with the schema and the alias when they are set (e.g. "Users AS u", "shop.Orders" or "Orders")
    /// </summary>
    /// <param name="dialect">The SQL dialect to use for formatting the table name</param>
    /// <param name="includeAlias">Whether to include the alias in the returned table name</param>
    /// <returns>The full table name, optionally including the alias</returns>
    string GetFullTableName(SqlDialectBase dialect, bool includeAlias = true);
}

/// <summary>
/// A table map that can be created knowing only its type, implemented by every generated map.
/// It is an interface because <see cref="TableMapFactory"/> and the crudders create the maps through a static abstract member, without reflection;
/// a map written by hand that cannot be created from its type implements <see cref="ITableMap"/> alone
/// </summary>
/// <typeparam name="TSelf">The map type itself</typeparam>
public interface ITableMap<TSelf> : ITableMap where TSelf : ITableMap<TSelf>
{
    /// <summary>
    /// Gets the generated default schema reference, or null for the factory default
    /// </summary>
    static virtual string? DefaultSchema => null;

    /// <summary>
    /// Creates a map of the table
    /// </summary>
    /// <param name="alias">The alias, or null for none</param>
    /// <param name="schema">The schema of the table, or null for the default one of the connection</param>
    /// <returns>The map</returns>
    static abstract TSelf Create(string? alias, string? schema);

    /// <summary>
    /// Gets the fixed schema references of column database types, before runtime resolution
    /// </summary>
    static virtual IReadOnlyList<string> TypeSchemaReferences => [];

    /// <summary>
    /// Creates a map using table and type schemas already resolved by the factory
    /// </summary>
    /// <param name="alias">The SQL alias</param>
    /// <param name="schema">The physical table schema</param>
    /// <param name="typeSchemas">The physical type schemas indexed by their generated references</param>
    /// <returns>The map</returns>
    static virtual TSelf Create(string? alias, string? schema, IReadOnlyDictionary<string, string> typeSchemas) => TSelf.Create(alias, schema);
}
