using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Zenze.Migrations;

/// <summary>
/// Applies the migration scripts of a directory to databases, in the order of their number. For each database it takes the lock of the migrations, creates the history table
/// when missing, checks that every script applied is still in the directory and unchanged (its SHA-256), then runs each new script in a transaction with its row of the history.
/// A script is plain SQL, also more statements, run as it is; on SQL Server it is divided on the lines with <c>GO</c>, as its tools do.
/// </summary>
/// <param name="options">The options</param>
public sealed partial class MigrationRunner(MigrationOptions options)
{
    /// <summary>
    /// Reads the scripts of the directory, in the order of their number: the files named <c>N.sql</c> or <c>N_name.sql</c>, with a name of letters, digits, dots, dashes and underscores; the other files are left out
    /// </summary>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The scripts</returns>
    /// <exception cref="DirectoryNotFoundException">Thrown when the directory does not exist</exception>
    /// <exception cref="MigrationException">Thrown when two scripts have the same number, or a number is too large</exception>
    public async Task<IReadOnlyList<MigrationScript>> GetScriptsAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(options.Directory)) throw new DirectoryNotFoundException($"The directory of the migrations {options.Directory} does not exist");

        //leggo i file N.sql e N_nome.sql, scartando gli altri
        List<MigrationScript> scripts = [];
        foreach (string path in Directory.EnumerateFiles(options.Directory, "*.sql"))
        {
            Match match = ScriptFileRegex().Match(Path.GetFileName(path));
            if (!match.Success) continue;
            if (!uint.TryParse(match.Groups["version"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint version)) throw new MigrationException($"The number of the script {Path.GetFileName(path)} is too large");
            scripts.Add(new MigrationScript(version, Path.GetFileName(path), await File.ReadAllBytesAsync(path, cancellationToken)));
        }

        //rifiuto due script con lo stesso numero, perché l'ordine tra loro non sarebbe deciso
        uint[] duplicates = [.. scripts.GroupBy(script => script.Version).Where(group => group.Count() > 1).Select(group => group.Key)];
        if (duplicates.Length > 0) throw new MigrationException($"More scripts have the numbers {string.Join(", ", duplicates)}");
        return [.. scripts.OrderBy(script => script.Version)];
    }

    /// <summary>
    /// Applies the scripts not yet applied to a database
    /// </summary>
    /// <param name="target">The database</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of scripts applied</returns>
    /// <exception cref="MigrationException">Thrown when two scripts have the same number, a number is too large, a script applied is missing or changed, or the lock is held by another instance beyond the timeout</exception>
    /// <exception cref="DirectoryNotFoundException">Thrown when the directory of the scripts does not exist</exception>
    /// <exception cref="DbException">Thrown when a script fails: the scripts before it stay applied</exception>
    /// <exception cref="DecoderFallbackException">Thrown when a script is not UTF-8 text</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the timeout of the lock is negative or longer than <see cref="int.MaxValue"/> seconds</exception>
    /// <exception cref="InvalidOperationException">Thrown when the options do not choose the database (e.g. <c>UseMySql()</c>)</exception>
    /// <exception cref="NotSupportedException">Thrown when a schema is given on SQLite or SQL Server</exception>
    public async Task<int> ApplyAsync(MigrationTarget target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (options.LockTimeout < TimeSpan.Zero || options.LockTimeout.TotalSeconds > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(options), options.LockTimeout, "The timeout of the lock must be between 0 and int.MaxValue seconds");
        MigrationStoreBase store = (options.CreateStore ?? throw new InvalidOperationException("Choose the database of the migrations: call UseMySql, UseMariaDb, UsePostgreSql, UseSqlite or UseSqlServer of its package on the options"))(target.Session, options);
        if (target.Schema != null) await store.SetSchemaAsync(target.Schema, cancellationToken);
        if (options.BeforeApply != null) await options.BeforeApply(target, cancellationToken);

        //tengo il lock per tutto il controllo e l'esecuzione, così un'altra istanza non applica gli stessi script insieme a questa
        int applied = 0;
        await store.AcquireLockAsync(cancellationToken);
        try
        {
            //controllo la storia prima di eseguire qualsiasi script: uno script applicato deve esserci ancora, uguale
            await store.EnsureCreatedAsync(cancellationToken);
            IReadOnlyList<MigrationScript> scripts = await GetScriptsAsync(cancellationToken);
            IReadOnlyDictionary<uint, MigrationRecord> history = await store.GetAppliedAsync(cancellationToken);
            Dictionary<uint, MigrationScript> byVersion = scripts.ToDictionary(script => script.Version);
            foreach (MigrationRecord record in history.Values)
            {
                if (!byVersion.TryGetValue(record.Version, out MigrationScript? script)) throw new MigrationException($"The script {record.Version} applied to {target.Name} is not in the directory of the migrations");
                if (!string.Equals(record.Hash, script.Hash, StringComparison.OrdinalIgnoreCase)) throw new MigrationException($"The script {script.FileName} applied to {target.Name} was changed after it was applied");
            }

            //eseguo ogni script nuovo in una transazione con la sua riga della storia, saltandolo se intanto un'altra istanza l'ha applicato
            foreach (MigrationScript script in scripts.Where(script => !history.ContainsKey(script.Version)))
            {
                //tolgo il BOM che alcuni editor scrivono all'inizio dei file UTF-8, perché il database non lo accetta
                string sql = new UTF8Encoding(false, true).GetString(script.Content.Span);
                if (sql.StartsWith('\uFEFF')) sql = sql[1..];

                //tolgo anche spazi e caratteri NUL in coda, che il database rifiuta come istruzione vuota dopo l'ultimo punto e virgola; l'impronta resta quella del file così com'è
                sql = sql.TrimEnd('\0', ' ', '\t', '\r', '\n');
                await target.Session.RunInTransactionAsync(async transactionToken =>
                {
                    if (await store.IsAppliedAsync(script.Version, transactionToken)) return;
                    foreach (string batch in store.GetBatches(sql))
                    {
                        await target.Session.ExecuteAsync(batch, null, transactionToken);
                    }
                    await store.AddRecordAsync(script, transactionToken);
                    applied++;
                }, cancellationToken: cancellationToken);
            }
        }
        finally
        {
            await store.ReleaseLockAsync(CancellationToken.None);
        }
        return applied;
    }

    /// <summary>
    /// Matches the file name of a script: a number, optionally followed by an underscore and a name, and <c>.sql</c>
    /// </summary>
    [GeneratedRegex(@"^(?<version>\d+)(?:_[A-Za-z0-9][A-Za-z0-9._-]*)?\.sql$")]
    private static partial Regex ScriptFileRegex();
}
