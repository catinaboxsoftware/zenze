using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Humanizer;
using Microsoft.CodeAnalysis.CSharp;

namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Turns database names into C# names
/// </summary>
public static class CodeNames
{
    /// <summary>
    /// Gets a name in PascalCase: the words separated by any character that is not a letter or a digit start with an uppercase letter, the rest is kept,
    /// but a word all in uppercase is lowered after its first letter (e.g. <c>created_at</c>, <c>createdAt</c> and <c>CREATED_AT</c> give <c>CreatedAt</c>);
    /// a name starting with a digit gets an underscore in front
    /// </summary>
    /// <param name="name">The database name</param>
    /// <returns>The name in PascalCase, or an empty string when the name has no letters or digits</returns>
    public static string GetPascalCase(string name)
    {
        StringBuilder pascal = new();
        foreach (string word in Regex.Split(name, @"[^\p{L}\p{Nd}]+").Where(word => word.Length > 0))
        {
            pascal.Append(char.ToUpperInvariant(word[0])).Append(word.Any(char.IsLower) ? word[1..] : word[1..].ToLowerInvariant());
        }
        return pascal.Length > 0 && char.IsDigit(pascal[0]) ? "_" + pascal : pascal.ToString();
    }

    /// <summary>
    /// Gets the name of a local variable or a parameter from a name in PascalCase, escaping it with <c>@</c> when it is a C# keyword (e.g. <c>Class</c> gives <c>@class</c>)
    /// </summary>
    /// <param name="pascalName">The name in PascalCase</param>
    /// <returns>The name in camelCase</returns>
    public static string GetCamelCase(string pascalName)
    {
        string camel = char.ToLowerInvariant(pascalName[0]) + pascalName[1..];
        return SyntaxFacts.GetKeywordKind(camel) == SyntaxKind.None ? camel : "@" + camel;
    }

    /// <summary>
    /// Gets the English singular of a name in PascalCase, changing only its last word, the one starting with the last uppercase letter after a lowercase letter or a digit
    /// (e.g. <c>OrderItems</c> gives <c>OrderItem</c>); a name already singular, or whose last word is a single letter, is kept
    /// </summary>
    /// <param name="pascalName">The name in PascalCase</param>
    /// <returns>The singular name</returns>
    public static string GetSingular(string pascalName)
    {
        int lastWord = Enumerable.Range(0, pascalName.Length).LastOrDefault(i => char.IsUpper(pascalName[i]) && (i == 0 || !char.IsUpper(pascalName[i - 1])));
        return pascalName.Length - lastWord < 2 ? pascalName : pascalName[..lastWord] + pascalName[lastWord..].Singularize(inputIsKnownToBePlural: false);
    }

    /// <summary>
    /// Gets the member names of the enumeration of an ENUM column: each value in PascalCase, <c>Empty</c> for an empty value, and a number after a name already used
    /// </summary>
    /// <param name="values">The values of the column, in declaration order</param>
    /// <returns>The member names, in the order of the values</returns>
    public static IReadOnlyList<string> GetEnumMemberNames(IReadOnlyList<string> values)
    {
        List<string> names = [];
        foreach (string value in values)
        {
            string name = GetPascalCase(value);
            if (name.Length == 0) name = "Empty";
            string unique = name;
            for (int i = 2; names.Contains(unique); i++)
            {
                unique = name + i;
            }
            names.Add(unique);
        }
        return names;
    }
}
