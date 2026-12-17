using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Zenze.Scaffolding.Generation;

/// <summary>
/// Writes the generated files to a directory: the generated parts are always overwritten, the parts written by hand are created only when missing,
/// and the generated files of tables or ENUM columns that no longer exist are deleted. The output directory belongs to the code of one schema:
/// generating two schemas in the same directory would delete the files of each other.
/// </summary>
public static class GeneratedFileWriter
{
    /// <summary>
    /// The folders that contain only generated files (<c>.g.cs</c>) in the ORM mode, relative to the output directory
    /// </summary>
    private static readonly string[] ORM_FOLDERS = ["Entities/Generated", "Enums", "TableMaps", "Crudders/Generated", "Readers/Generated"];

    /// <summary>
    /// The folders that contain only generated files in the query mode: the folders of the entities and the crudders are left as they are
    /// </summary>
    private static readonly string[] QUERY_FOLDERS = ["Enums", "TableMaps"];

    /// <summary>
    /// Writes files to a directory, creating the folders they need, and deletes the generated files left by a previous generation that are no longer produced
    /// </summary>
    /// <param name="directory">The output directory</param>
    /// <param name="files">The files, with paths relative to the directory</param>
    /// <param name="mode">The mode the files were generated with, which says the folders whose old generated files are deleted</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The paths of the files written and deleted, relative to the directory; the parts written by hand that already exist are left out</returns>
    public static async Task<(IReadOnlyList<string> Written, IReadOnlyList<string> Deleted)> WriteAsync(string directory, IReadOnlyList<GeneratedFile> files, ScaffoldMode mode = ScaffoldMode.Orm, CancellationToken cancellationToken = default)
    {
        //scrivo i file, senza mai sovrascrivere la parte scritta a mano, che contiene il codice di chi usa le classi
        List<string> written = [];
        foreach (GeneratedFile file in files)
        {
            string path = Path.Combine(directory, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (file.IsUserFile && File.Exists(path)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? directory);
            await File.WriteAllTextAsync(path, file.Content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), cancellationToken);
            written.Add(file.RelativePath);
        }

        //cancello i file generati che questa generazione non produce più, come quelli di una tabella eliminata, ma non tutti quando non ne produce nessuno (per esempio un database sbagliato)
        List<string> deleted = files.Count == 0 ? [] : [.. GetObsoleteFiles(directory, files, mode)];
        foreach (string relativePath in deleted)
        {
            File.Delete(Path.Combine(directory, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }
        return (written, deleted);
    }

    /// <summary>
    /// Compares the files of a directory with the ones just generated, without writing: the parts written by hand do not count, nor do the line endings, which Git can change
    /// </summary>
    /// <param name="directory">The output directory</param>
    /// <param name="files">The files, with paths relative to the directory</param>
    /// <param name="mode">The mode the files were generated with, which says the folders whose old generated files count</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The paths of the files to write, missing or different, and of the ones to delete, relative to the directory; both empty when the code is up to date</returns>
    public static async Task<(IReadOnlyList<string> Outdated, IReadOnlyList<string> Obsolete)> CompareAsync(string directory, IReadOnlyList<GeneratedFile> files, ScaffoldMode mode = ScaffoldMode.Orm, CancellationToken cancellationToken = default)
    {
        List<string> outdated = [];
        foreach (GeneratedFile file in files.Where(file => !file.IsUserFile))
        {
            string path = Path.Combine(directory, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path) || (await File.ReadAllTextAsync(path, cancellationToken)).ReplaceLineEndings("\n") != file.Content.ReplaceLineEndings("\n"))
            {
                outdated.Add(file.RelativePath);
            }
        }
        return (outdated, GetObsoleteFiles(directory, files, mode));
    }

    /// <summary>
    /// Gets the generated files of a directory that a generation no longer produces, such as the ones of a table that no longer exists
    /// </summary>
    /// <param name="directory">The output directory</param>
    /// <param name="files">The files of the generation</param>
    /// <param name="mode">The mode of the generation</param>
    /// <returns>The paths, relative to the directory</returns>
    private static IReadOnlyList<string> GetObsoleteFiles(string directory, IReadOnlyList<GeneratedFile> files, ScaffoldMode mode)
    {
        HashSet<string> generated = new(files.Select(file => file.RelativePath), StringComparer.OrdinalIgnoreCase);
        return [.. (mode == ScaffoldMode.Orm ? ORM_FOLDERS : QUERY_FOLDERS)
            .Select(folder => Path.Combine(directory, folder.Replace('/', Path.DirectorySeparatorChar)))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetFiles(folder, "*.g.cs"))
            .Select(path => Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(path => !generated.Contains(path))];
    }
}
