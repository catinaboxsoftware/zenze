using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;

namespace Zenze.Orm.SqlServer;

/// <summary>
/// Writes of the crudder specific to SQL Server that need the Microsoft.Data.SqlClient driver
/// </summary>
public static class SqlClientCrudderExtensions
{
    /// <summary>
    /// Loads entities with the bulk copy of SQL Server, much faster than the multi-row INSERT of <c>BulkInsertAsync</c> for thousands of rows.
    /// The columns written are the ones set on the entities, as <c>BulkInsertAsync</c> takes them, an identity key included, and the rows of the same columns go in one bulk copy; all of them run in one transaction (the one in progress, or a new one).
    /// The constraints are checked and the triggers run, as with an INSERT. A row the database refuses fails the whole load, no hook runs and the rows are not read back; when it ends the changes of every entity are cleared.
    /// The session must be on Microsoft.Data.SqlClient
    /// </summary>
    /// <typeparam name="TSelf">The crudder</typeparam>
    /// <typeparam name="TTableMap">The map of the table</typeparam>
    /// <typeparam name="TEntity">The entity</typeparam>
    /// <param name="crudder">The crudder</param>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows copied</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity, or the session is not on Microsoft.Data.SqlClient</exception>
    public static Task<int> BulkCopyAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
        where TTableMap : TableMapBase, ITableMap<TTableMap>
        where TEntity : EntityBase<TEntity>, new()
    {
        ArgumentNullException.ThrowIfNull(crudder);
        return crudder.BulkWriteAsync(entities, async (session, columns, rows, ct) =>
        {
            //prendo la connessione da un comando della sessione, che la apre e la tiene nella transazione in corso, alla quale la copia partecipa
            await using DbCommand command = await session.GetCommandAsync("SELECT 1", null, ct);
            SqlConnection connection = command.Connection as SqlConnection ?? throw new InvalidOperationException("BulkCopyAsync needs a session on Microsoft.Data.SqlClient");

            //scrivo gli stessi valori di un INSERT: controllo i vincoli, eseguo i trigger, tengo i NULL e le chiavi impostate; la durata la decide il token, non un tempo massimo
            const SqlBulkCopyOptions OPTIONS = SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.FireTriggers | SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.KeepIdentity;
            using SqlBulkCopy bulkCopy = new(connection, OPTIONS, command.Transaction as SqlTransaction) { DestinationTableName = session.Dialect.WrapTableName(crudder.Table.QualifiedName), BulkCopyTimeout = 0 };
            using DataTable table = new();
            foreach (ColumnMap column in columns)
            {
                table.Columns.Add(column.Name, typeof(object));
                bulkCopy.ColumnMappings.Add(column.Name, column.Name);
            }
            foreach (object?[] row in rows)
            {
                table.Rows.Add([.. row.Select(value => (value is DbValueExpression { Expression: ValueExpression converted } ? converted.Value : value) ?? DBNull.Value)]);
            }
            await bulkCopy.WriteToServerAsync(table, ct);
            return rows.Count;
        }, cancellationToken);
    }
}
