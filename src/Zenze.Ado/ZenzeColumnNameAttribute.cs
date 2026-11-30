using System;

namespace Zenze.Ado;

/// <summary>
/// Names the column of a result that a property or a constructor parameter of a row type reads, when the name is not the one of the member:
/// without it the member reads the column with its own name, ignoring case and underscores (<c>NameLength</c> reads <c>name_length</c>)
/// </summary>
/// <param name="name">The name of the column in the result</param>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
public sealed class ZenzeColumnNameAttribute(string name) : Attribute
{
    /// <summary>
    /// Gets the name of the column in the result
    /// </summary>
    public string Name { get; } = name;
}
