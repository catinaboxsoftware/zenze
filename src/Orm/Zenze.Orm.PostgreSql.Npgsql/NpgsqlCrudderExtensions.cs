using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NpgsqlTypes;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;

namespace Zenze.Orm.PostgreSql;

/// <summary>
/// Writes of the crudder specific to PostgreSQL that need the Npgsql driver
/// </summary>
public static class NpgsqlCrudderExtensions
{
    /// <summary>
    /// Loads entities with the binary <c>COPY</c> of PostgreSQL, much faster than the multi-row INSERT of <c>BulkInsertAsync</c> for thousands of rows.
    /// The columns written are the ones set on the entities, as <c>BulkInsertAsync</c> takes them, and the rows of the same columns go in one COPY; all the COPYs run in one transaction (the one in progress, or a new one).
    /// COPY cannot skip the rows the database refuses (a conflict on a unique key fails the whole load), no hook runs and the rows are not read back; when it ends the changes of every entity are cleared.
    /// The session must be on Npgsql
    /// </summary>
    /// <typeparam name="TSelf">The crudder</typeparam>
    /// <typeparam name="TTableMap">The map of the table</typeparam>
    /// <typeparam name="TEntity">The entity</typeparam>
    /// <param name="crudder">The crudder</param>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows copied</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity, or the session is not on Npgsql</exception>
    public static Task<int> BulkCopyAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
        where TTableMap : TableMapBase, ITableMap<TTableMap>
        where TEntity : EntityBase<TEntity>, new()
    {
        ArgumentNullException.ThrowIfNull(crudder);
        return crudder.BulkWriteAsync(entities, async (session, columns, rows, ct) =>
        {
            //prendo la connessione da un comando della sessione, che la apre e la tiene nella transazione in corso, alla quale la COPY partecipa
            await using DbCommand command = await session.GetCommandAsync("SELECT 1", null, ct);
            NpgsqlConnection connection = command.Connection as NpgsqlConnection ?? throw new InvalidOperationException("BulkCopyAsync needs a session on Npgsql");
            string sql = $"COPY {session.Dialect.WrapTableName(crudder.Table.QualifiedName)} ({string.Join(", ", columns.Select(column => session.Dialect.WrapColumnName(column.Name)))}) FROM STDIN (FORMAT BINARY)";
            await using NpgsqlBinaryImporter importer = await connection.BeginBinaryImportAsync(sql, ct);
            foreach (object?[] row in rows)
            {
                await importer.StartRowAsync(ct);
                foreach (object? value in row)
                {
                    //COPY non accetta cast: del valore con il cast scrivo quello convertito, con il tipo dove il formato binario cambia
                    DbValueExpression? dbValue = value as DbValueExpression;
                    object? item = dbValue?.Expression is ValueExpression expression ? expression.Value : value;
                    if (item is null)
                    {
                        await importer.WriteNullAsync(ct);
                    }
                    else if (dbValue is { DbTypeName: "jsonb" })
                    {
                        await importer.WriteAsync(item, NpgsqlDbType.Jsonb, ct);
                    }
                    else if (dbValue != null && item is Array)
                    {
                        string typeName = dbValue.DbTypeName.Replace("\"", "");
                        await importer.WriteAsync(item, string.IsNullOrEmpty(dbValue.DbTypeOwnerSchema) ? typeName : $"{dbValue.DbTypeOwnerSchema}.{typeName}", ct);
                    }
                    else
                    {
                        await importer.WriteAsync(item, ct);
                    }
                }
            }
            return (int)await importer.CompleteAsync(ct);
        }, cancellationToken);
    }
}
