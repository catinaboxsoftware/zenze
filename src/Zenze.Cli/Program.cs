using System;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Zenze.Cli;
using Zenze.Migrations;

//mostro l'uso dei comandi quando è chiesto
if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
{
    await Console.Out.WriteLineAsync(args.FirstOrDefault() == "migrate" ? MigrateArguments.USAGE : ScaffoldArguments.USAGE + Environment.NewLine + MigrateArguments.USAGE);
    return args.Length == 0 ? 2 : 0;
}

//leggo gli argomenti del comando, mostrando l'uso quando sono sbagliati, poi lo eseguo riportando gli errori del database, dello schema e dei file senza lo stack
bool isMigrate = args[0] == "migrate";
try
{
    if (isMigrate)
    {
        MigrateArguments migrateArguments = MigrateArguments.Parse(args, Environment.GetEnvironmentVariable("ZENZE_CONNECTION"));
        return await RunAsync(() => MigrateRunner.RunAsync(migrateArguments, Console.Out));
    }
    ScaffoldArguments scaffoldArguments = ScaffoldArguments.Parse(args, Environment.GetEnvironmentVariable("ZENZE_CONNECTION"));
    return await RunAsync(() => ScaffoldRunner.RunAsync(scaffoldArguments, Console.Out));
}
catch (ArgumentException exception)
{
    await Console.Error.WriteLineAsync(exception.Message);
    await Console.Error.WriteLineAsync(isMigrate ? MigrateArguments.USAGE : ScaffoldArguments.USAGE);
    return 2;
}

//eseguo un comando, trasformando gli errori attesi in un messaggio e nel codice di uscita 1
static async Task<int> RunAsync(Func<Task<int>> command)
{
    try
    {
        return await command();
    }
    catch (Exception exception) when (exception is DbException or MigrationException or InvalidOperationException or NotSupportedException or ArgumentException or IOException or UnauthorizedAccessException)
    {
        await Console.Error.WriteLineAsync(exception.Message);
        return 1;
    }
}
