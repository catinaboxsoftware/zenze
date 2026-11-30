using System.Collections.Generic;
using Zenze.Queries;
using Zenze.Queries.Mapping;

namespace Zenze.Orm;

/// <summary>
/// A crudder that can be created knowing only its type, implemented by every generated crudder.
/// It is an interface because <see cref="CrudderFactory"/> creates the crudders through a static abstract member, without reflection;
/// the generated crudders implement it explicitly and have a private constructor, so that they are created only by the factory, with its session, hooks and default schema.
/// </summary>
/// <typeparam name="TSelf">The crudder type</typeparam>
public interface ICrudder<TSelf> where TSelf : ICrudder<TSelf>
{
    /// <summary>
    /// Creates a crudder with a new map of its table
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="alias">The alias of the table, or null for none</param>
    /// <param name="schema">The schema of the table, or null for the default one of the connection</param>
    /// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
    /// <returns>The crudder</returns>
    static abstract TSelf Create(QuerySession session, string? alias, string? schema, IReadOnlyList<ICrudderHook> hooks);
}

/// <summary>
/// A crudder that can be created on a map of its table created before, implemented by every generated crudder.
/// It is an interface because <see cref="CrudderFactory"/> creates the crudders through a static abstract member, and only the crudders of that map type.
/// </summary>
/// <typeparam name="TSelf">The crudder type</typeparam>
/// <typeparam name="TTableMap">The map of its table</typeparam>
public interface ICrudder<TSelf, TTableMap> : ICrudder<TSelf> where TSelf : ICrudder<TSelf, TTableMap> where TTableMap : ITableMap
{
    /// <summary>
    /// Creates a crudder on a map of its table, which keeps its alias and schema
    /// </summary>
    /// <param name="session">The database session</param>
    /// <param name="table">The map of the table</param>
    /// <param name="hooks">The hooks run after every write on the row of an entity, in order</param>
    /// <returns>The crudder</returns>
    static abstract TSelf Create(QuerySession session, TTableMap table, IReadOnlyList<ICrudderHook> hooks);
}
