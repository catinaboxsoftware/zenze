using System;
using System.IO;
using System.Threading.Tasks;

namespace Zenze.Cli;

/// <summary>
/// Runs the <c>zenze guide</c> command: writes the guide for the AI assistants, the <c>llms.txt</c> of the repository as it was when the tool was made
/// </summary>
public static class GuideCommand
{
    /// <summary>
    /// Holds the usage of the command
    /// </summary>
    public const string USAGE = """
        Usage: zenze guide

        Writes the guide for an AI assistant that writes code with this version of Zenze, to read or to save in the project
        (e.g. zenze guide > docs/zenze.md).
        """;

    /// <summary>
    /// Writes the guide
    /// </summary>
    /// <param name="output">Where the guide is written</param>
    /// <returns>The exit code, 0</returns>
    public static async Task<int> RunAsync(TextWriter output)
    {
        await using Stream stream = typeof(GuideCommand).Assembly.GetManifestResourceStream("llms.txt") ?? throw new InvalidOperationException("The guide is not embedded in the tool");
        using StreamReader reader = new(stream);
        await output.WriteAsync(await reader.ReadToEndAsync());
        return 0;
    }
}
