using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Zenze.Migrations.SqlServer;

/// <summary>
/// Divides a SQL Server script on the lines with <c>GO</c>, which is a command of its tools and not of the database: sent to the server it would be read as a name
/// </summary>
public static partial class SqlServerScript
{
    /// <summary>
    /// Gets the parts of a script between the lines that contain only <c>GO</c>, in any case and with an optional number of times to run the part before it (<c>GO 5</c>);
    /// a <c>GO</c> inside a text, a quoted name or a comment is left where it is
    /// </summary>
    /// <param name="sql">The text of the script</param>
    /// <returns>The parts that are not empty, in order</returns>
    public static IReadOnlyList<string> GetBatches(string sql)
    {
        List<string> batches = [];
        StringBuilder batch = new();

        //tengo il carattere che chiude il testo o il nome in cui mi trovo, e la profondità dei commenti, che SQL Server annida
        char? closing = null;
        int commentDepth = 0;
        foreach (string line in sql.Split('\n'))
        {
            Match separator = SeparatorRegex().Match(line);
            if (closing == null && commentDepth == 0 && separator.Success)
            {
                int count = separator.Groups["count"].Success ? int.Parse(separator.Groups["count"].Value, CultureInfo.InvariantCulture) : 1;
                AddBatch(batches, batch, count);
                continue;
            }

            batch.Append(line).Append('\n');
            for (int i = 0; i < line.Length; i++)
            {
                char next = i + 1 < line.Length ? line[i + 1] : '\0';
                if (closing != null)
                {
                    //una chiusura raddoppiata richiude e riapre subito, quindi non serve distinguerla
                    if (line[i] == closing)
                    {
                        closing = null;
                    }
                }
                else if (line[i] == '/' && next == '*')
                {
                    commentDepth++;
                    i++;
                }
                else if (commentDepth > 0)
                {
                    if (line[i] == '*' && next == '/')
                    {
                        commentDepth--;
                        i++;
                    }
                }
                else if (line[i] == '-' && next == '-')
                {
                    break;
                }
                else if (line[i] is '\'' or '"' or '[')
                {
                    closing = line[i] == '[' ? ']' : line[i];
                }
            }
        }
        AddBatch(batches, batch, 1);
        return batches;
    }

    /// <summary>
    /// Adds the part read so far, when it is not empty, and starts the next one
    /// </summary>
    /// <param name="batches">The parts</param>
    /// <param name="batch">The text of the part</param>
    /// <param name="count">How many times the part runs</param>
    private static void AddBatch(List<string> batches, StringBuilder batch, int count)
    {
        string text = batch.ToString().Trim();
        batch.Clear();
        for (int i = 0; i < count && text.Length > 0; i++)
        {
            batches.Add(text);
        }
    }

    /// <summary>
    /// Matches a line with only <c>GO</c>, an optional count and an optional comment
    /// </summary>
    [GeneratedRegex(@"^\s*GO(?:\s+(?<count>\d{1,9}))?\s*;?\s*(?:--.*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex SeparatorRegex();
}
