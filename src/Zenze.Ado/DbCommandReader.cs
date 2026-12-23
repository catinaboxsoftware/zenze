using System;
using System.Data.Common;
using System.Threading.Tasks;

namespace Zenze.Ado;

/// <summary>
/// Represents a data reader together with the command that produced it: disposing it closes the reader and then the command, so neither is left open
/// </summary>
/// <param name="command">The command</param>
/// <param name="reader">The reader of the command</param>
public sealed class DbCommandReader(DbCommand command, DbDataReader reader) : IAsyncDisposable
{
    /// <summary>
    /// Gets the command that produced the reader
    /// </summary>
    public DbCommand Command { get; } = command;

    /// <summary>
    /// Gets the reader, positioned before the first row
    /// </summary>
    public DbDataReader Reader { get; } = reader;

    /// <summary>
    /// Closes the reader and then the command
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await Reader.DisposeAsync();
        }
        finally
        {
            await Command.DisposeAsync();
        }
    }
}
