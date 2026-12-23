using System;
using System.Data.Common;
using System.Threading.Tasks;

namespace Zenze.Ado;

/// <summary>
/// Represents a data reader together with the batch that produced it: the results of the commands of the batch follow one another (see <see cref="DbDataReader.NextResultAsync()"/>),
/// skipping the commands without a result set (e.g. an INSERT), but not the results without rows; disposing it closes the reader and then the batch
/// </summary>
/// <param name="batch">The batch</param>
/// <param name="reader">The reader of the batch</param>
public sealed class DbBatchReader(DbBatch batch, DbDataReader reader) : IAsyncDisposable
{
    /// <summary>
    /// Gets the batch that produced the reader
    /// </summary>
    public DbBatch Batch { get; } = batch;

    /// <summary>
    /// Gets the reader, positioned before the first row of the first result
    /// </summary>
    public DbDataReader Reader { get; } = reader;

    /// <summary>
    /// Closes the reader and then the batch
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await Reader.DisposeAsync();
        }
        finally
        {
            await Batch.DisposeAsync();
        }
    }
}
