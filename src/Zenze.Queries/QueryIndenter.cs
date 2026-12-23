using System;
using System.Collections.Generic;
using System.Text;

namespace Zenze.Queries;

/// <summary>
/// Writes the SQL of a query one clause per line, with the subqueries indented: it reads the text written by the dialect, skipping strings,
/// quoted identifiers and comments, and goes to a new line before the clause keywords of each query, written in uppercase as Zenze writes them
/// </summary>
internal static class QueryIndenter
{
    /// <summary>
    /// Holds the indentation of each level of subquery
    /// </summary>
    private const string INDENT = "    ";

    /// <summary>
    /// Holds the keywords that start a line; a keyword is matched only as a whole word, so the order does not matter
    /// </summary>
    private static readonly string[] _clauseKeywords =
    [
        "ON DUPLICATE KEY UPDATE", "LOCK IN SHARE MODE", "INNER JOIN", "RIGHT JOIN", "CROSS JOIN", "ON CONFLICT", "LEFT JOIN", "FULL JOIN",
        "FOR UPDATE", "FOR SHARE", "INTERSECT", "RETURNING", "GROUP BY", "ORDER BY", "HAVING", "VALUES", "SELECT", "OFFSET", "EXCEPT", "WHERE",
        "UNION", "LIMIT", "FROM", "WITH", "SET", "USING", "WHEN MATCHED", "WHEN NOT MATCHED", "OUTPUT"
    ];

    /// <summary>
    /// Writes a query one clause per line
    /// </summary>
    /// <param name="sql">The compact SQL text</param>
    /// <param name="isBackslashEscape">Whether a backslash escapes the next character in a string (e.g. MySQL)</param>
    /// <param name="isBracketQuote">Whether identifiers are quoted in square brackets (e.g. SQL Server)</param>
    /// <returns>The indented SQL text</returns>
    public static string Indent(string sql, bool isBackslashEscape, bool isBracketQuote)
    {
        StringBuilder output = new(sql.Length + 64);
        Stack<bool> parentheses = new();
        int level = 0;
        int lineStart = 0;
        int i = 0;
        while (i < sql.Length)
        {
            char c = sql[i];

            //copio così come sono stringhe e identificatori tra virgolette, dove le parole chiave non contano: la virgoletta di chiusura raddoppiata ne fa parte, e dove il database lo prevede (MySQL) anche il carattere dopo una barra rovesciata, tranne che negli identificatori tra backtick
            if (c is '\'' or '"' or '`' || (isBracketQuote && c == '['))
            {
                char quote = c == '[' ? ']' : c;
                int quoteEnd = i + 1;
                while (quoteEnd < sql.Length)
                {
                    if (isBackslashEscape && c is not ('`' or '[') && sql[quoteEnd] == '\\')
                    {
                        quoteEnd += 2;
                        continue;
                    }
                    if (sql[quoteEnd] == quote)
                    {
                        if (quoteEnd + 1 < sql.Length && sql[quoteEnd + 1] == quote)
                        {
                            quoteEnd += 2;
                            continue;
                        }
                        quoteEnd++;
                        break;
                    }
                    quoteEnd++;
                }
                quoteEnd = Math.Min(quoteEnd, sql.Length);
                output.Append(sql, i, quoteEnd - i);
                i = quoteEnd;
                continue;
            }

            //copio i commenti così come sono; un commento a inizio riga (il tag della query) resta su una riga sua
            if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                int end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? sql.Length : end + 2;
                bool isLineStart = output.Length == lineStart + level * INDENT.Length;
                output.Append(sql, i, end - i);
                i = end;
                if (isLineStart && i < sql.Length && sql[i] == ' ')
                {
                    lineStart = AppendNewLine(output, level);
                    i = SkipSpaces(sql, i);
                }
                continue;
            }

            //una parentesi seguita da SELECT o WITH, anche dopo il tag della sottoquery, apre una sottoquery, che va a capo e rientra; le altre restano sulla riga
            if (c == '(')
            {
                int next = SkipSpaces(sql, i + 1);
                while (next + 1 < sql.Length && sql[next] == '/' && sql[next + 1] == '*')
                {
                    int commentEnd = sql.IndexOf("*/", next + 2, StringComparison.Ordinal);
                    next = commentEnd < 0 ? sql.Length : SkipSpaces(sql, commentEnd + 2);
                }
                bool isSubquery = StartsWithWord(sql, next, "SELECT") || StartsWithWord(sql, next, "WITH");
                parentheses.Push(isSubquery);
                output.Append('(');
                if (isSubquery)
                {
                    level++;
                    lineStart = AppendNewLine(output, level);
                    i = SkipSpaces(sql, i + 1);
                    continue;
                }
                i++;
                continue;
            }

            //chiudendo una sottoquery torno a capo al livello della query che la contiene
            if (c == ')')
            {
                if (parentheses.Count > 0 && parentheses.Pop())
                {
                    level--;
                    TrimEnd(output);
                    lineStart = AppendNewLine(output, level);
                }
                output.Append(')');
                i++;
                continue;
            }

            //prima di una parola chiave di clausola della query corrente vado a capo, salvo i casi in cui fa parte della clausola precedente
            if (c == ' ' && (parentheses.Count == 0 || parentheses.Peek()))
            {
                int next = i + 1;
                string? keyword = Array.Find(_clauseKeywords, candidate => StartsWithWord(sql, next, candidate));
                bool isBreak = false;
                if (keyword != null)
                {
                    //resta sulla riga: FROM dopo DELETE e i suoi hint o dopo IS DISTINCT, SET dopo DO UPDATE, SET e VALUES delle clausole WHEN di MERGE, OFFSET sulla riga del suo LIMIT, WITH di WITH ROLLUP e degli hint di una tabella (WITH (...)), e VALUES non seguito da uno spazio, che è la funzione VALUES(c) dell'upsert di MariaDB
                    string line = output.ToString(lineStart, output.Length - lineStart).TrimStart();
                    char after = next + keyword.Length < sql.Length ? sql[next + keyword.Length] : ' ';
                    isBreak = keyword switch
                    {
                        "FROM" => !(line.StartsWith("DELETE", StringComparison.Ordinal) && (line == "DELETE" || line.EndsWith("*/", StringComparison.Ordinal)))
                            && !line.EndsWith("DISTINCT", StringComparison.Ordinal),
                        "SET" => !line.EndsWith("DO UPDATE", StringComparison.Ordinal) && !line.StartsWith("WHEN", StringComparison.Ordinal),
                        "OFFSET" => !line.StartsWith("LIMIT", StringComparison.Ordinal),
                        "WITH" => !StartsWithWord(sql, next + keyword.Length + 1, "ROLLUP") && !sql.AsSpan(next + keyword.Length).StartsWith(" ("),
                        "VALUES" => after == ' ' && !line.StartsWith("WHEN", StringComparison.Ordinal),
                        _ => true
                    };
                }
                if (isBreak)
                {
                    TrimEnd(output);
                    lineStart = AppendNewLine(output, level);
                    i = next;
                    continue;
                }
            }

            output.Append(c);
            i++;
        }
        return output.ToString();
    }

    /// <summary>
    /// Gets whether a word starts at a position, followed by a character that cannot be part of it
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="position">The position</param>
    /// <param name="word">The word, in uppercase</param>
    /// <returns>True if the word starts there</returns>
    private static bool StartsWithWord(string sql, int position, string word) => string.CompareOrdinal(sql, position, word, 0, word.Length) == 0 && (position + word.Length == sql.Length || !(char.IsLetterOrDigit(sql[position + word.Length]) || sql[position + word.Length] == '_'));

    /// <summary>
    /// Gets the position of the first character that is not a space
    /// </summary>
    /// <param name="sql">The SQL text</param>
    /// <param name="position">The position to start from</param>
    /// <returns>The position</returns>
    private static int SkipSpaces(string sql, int position)
    {
        while (position < sql.Length && sql[position] == ' ')
        {
            position++;
        }
        return position;
    }

    /// <summary>
    /// Removes the spaces at the end of the text written so far
    /// </summary>
    /// <param name="output">The text</param>
    private static void TrimEnd(StringBuilder output)
    {
        while (output.Length > 0 && output[^1] == ' ')
        {
            output.Length--;
        }
    }

    /// <summary>
    /// Starts a new line with the indentation of a level
    /// </summary>
    /// <param name="output">The text</param>
    /// <param name="level">The level of subquery</param>
    /// <returns>The position where the new line starts</returns>
    private static int AppendNewLine(StringBuilder output, int level)
    {
        output.Append('\n');
        int lineStart = output.Length;
        for (int i = 0; i < level; i++)
        {
            output.Append(INDENT);
        }
        return lineStart;
    }
}
