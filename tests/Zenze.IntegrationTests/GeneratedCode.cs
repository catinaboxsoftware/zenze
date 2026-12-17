using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Xunit;

namespace Zenze.IntegrationTests;

/// <summary>
/// Compiles the code written by the scaffold command together with a program that uses it
/// </summary>
public static class GeneratedCode
{
    /// <summary>
    /// Compiles and loads the code, failing also on the warnings of the generated files
    /// </summary>
    /// <param name="directory">The output directory of the command</param>
    /// <param name="programs">The sources of the programs</param>
    /// <returns>The assembly, in a context of its own</returns>
    public static Assembly Compile(string directory, IEnumerable<string> programs)
    {
        string[] assemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator);
        IEnumerable<SyntaxTree> generated = Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories).Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path));
        CSharpCompilation compilation = CSharpCompilation.Create("Generated" + Guid.NewGuid().ToString("N"), generated.Concat(programs.Select(program => CSharpSyntaxTree.ParseText(program))), assemblies.Select(path => MetadataReference.CreateFromFile(path)), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using MemoryStream stream = new();
        EmitResult emitted = compilation.Emit(stream);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
        Assert.Empty(emitted.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning && diagnostic.Location.SourceTree?.FilePath.EndsWith(".g.cs", StringComparison.Ordinal) == true));
        return new AssemblyLoadContext("generated", isCollectible: false).LoadFromStream(new MemoryStream(stream.ToArray()));
    }
}
