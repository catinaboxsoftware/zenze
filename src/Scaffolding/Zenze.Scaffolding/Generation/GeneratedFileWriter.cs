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
    private static readonly string[] ORM_FOLDERS = ["Entities/Generated", "Enums", "TableMaps", "Crudders/Generated"];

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
        if (files.Count == 0) return (written, []);
        HashSet<string> generated = new(files.Select(file => file.RelativePath), StringComparer.OrdinalIgnoreCase);
        List<string> deleted = [];
        foreach (string folder in mode == ScaffoldMode.Orm ? ORM_FOLDERS : QUERY_FOLDERS)
        {
            string folderPath = Path.Combine(directory, folder.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(folderPath)) continue;
            foreach (string path in Directory.GetFiles(folderPath, "*.g.cs"))
            {
                string relativePath = Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/');
                if (generated.Contains(relativePath)) continue;
                File.Delete(path);
                deleted.Add(relativePath);
            }
        }
        return (written, deleted);
    }
}
