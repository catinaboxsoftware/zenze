using System.IO;
using System.Threading.Tasks;
using Xunit;
using Zenze.Scaffolding.Generation;

namespace Zenze.Tests;

/// <summary>
/// Protects the generated files when a generation produces none, e.g. on the wrong database: they are not deleted, but they do not match.
/// </summary>
public sealed class GeneratedFileWriterTests
{
    /// <summary>
    /// Checks that without generated files the writer deletes nothing, while the comparison reports the files that are there.
    /// </summary>
    [Fact]
    public async Task AnEmptyGenerationDeletesNothingButDoesNotMatch()
    {
        string directory = Directory.CreateTempSubdirectory("zenze-empty-").FullName;
        try
        {
            await GeneratedFileWriter.SaveAsync(directory, [new GeneratedFile("TableMaps/UserTableMap.g.cs", "class A;", IsUserFile: false)]);
            Assert.Empty((await GeneratedFileWriter.SaveAsync(directory, [])).Deleted);
            Assert.Equal("TableMaps/UserTableMap.g.cs", Assert.Single((await GeneratedFileWriter.GetDifferencesAsync(directory, [])).Obsolete));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
