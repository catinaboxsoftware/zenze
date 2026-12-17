using System;

namespace Zenze.Queries.Predicates;

/// <summary>
/// Builds the patterns of LIKE from a text written by the user, whose <c>%</c>, <c>_</c> and <c>[</c> (a wildcard on SQL Server) must be matched as text
/// </summary>
public static class LikePattern
{
    /// <summary>
    /// Escapes the wildcards and the escape character of a text, to put it in a LIKE pattern with the same escape character
    /// (e.g. <c>AddLike(u.Name, $"%{LikePattern.Escape(search, '\\')}%", '\\')</c> finds the names that contain the text searched)
    /// </summary>
    /// <param name="text">The text written by the user</param>
    /// <param name="escape">The escape character, given also to the LIKE predicate</param>
    /// <returns>The text with <c>%</c>, <c>_</c>, <c>[</c> and the escape character preceded by the escape character</returns>
    /// <exception cref="ArgumentException">Thrown when the escape character is a wildcard</exception>
    public static string Escape(string text, char escape)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (escape is '%' or '_' or '[') throw new ArgumentException("The escape character cannot be a wildcard", nameof(escape));
        return text.Replace(escape.ToString(), $"{escape}{escape}").Replace("%", $"{escape}%").Replace("_", $"{escape}_").Replace("[", $"{escape}[");
    }
}
