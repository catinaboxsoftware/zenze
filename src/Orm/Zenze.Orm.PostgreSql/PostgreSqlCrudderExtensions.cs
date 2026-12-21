using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Zenze.Ado;
using Zenze.Queries;
using Zenze.Queries.Expressions;
using Zenze.Queries.Mapping;

namespace Zenze.Orm.PostgreSql;

/// <summary>
/// Writes of the crudder specific to PostgreSQL, on any ADO.NET driver that accepts .NET arrays as parameters
/// </summary>
public static class PostgreSqlCrudderExtensions
{
    /// <summary>
    /// Inserts entities with <c>INSERT INTO t (a, b) SELECT unnest(@p0), unnest(@p1)</c>: one array parameter for each column instead of one parameter for each value,
    /// so the rows with the same columns go in one statement whatever their number, without the limit of 65,535 parameters that splits <c>BulkInsertAsync</c>.
    /// The columns written are the ones set on the entities, as <c>BulkInsertAsync</c> takes them, and all the statements run in one transaction (the one in progress, or a new one).
    /// A row the database refuses fails the whole insert, no hook runs and the rows are not read back; when it ends the changes of every entity are cleared
    /// </summary>
    /// <typeparam name="TSelf">The crudder</typeparam>
    /// <typeparam name="TTableMap">The map of the table</typeparam>
    /// <typeparam name="TEntity">The entity</typeparam>
    /// <param name="crudder">The crudder</param>
    /// <param name="entities">The entities</param>
    /// <param name="cancellationToken">Cancels the operation</param>
    /// <returns>The number of rows inserted</returns>
    /// <exception cref="InvalidOperationException">Thrown when no column is set on an entity</exception>
    /// <exception cref="NotSupportedException">Thrown when the session is not on PostgreSQL, or an array column has a value: unnest would expand it to more rows, so use <c>BulkInsertAsync</c></exception>
    public static Task<int> BulkInsertUnnestAsync<TSelf, TTableMap, TEntity>(this CrudderBase<TSelf, TTableMap, TEntity> crudder, IEnumerable<TEntity> entities, CancellationToken cancellationToken = default)
        where TSelf : CrudderBase<TSelf, TTableMap, TEntity>
        where TTableMap : TableMapBase, ITableMap<TTableMap>
        where TEntity : EntityBase<TEntity>, new()
    {
        ArgumentNullException.ThrowIfNull(crudder);
        return crudder.BulkWriteAsync(entities, (session, columns, rows, ct) =>
        {
            if (session.Provider != DatabaseProvider.PostgreSql)
            {
                throw new NotSupportedException($"BulkInsertUnnestAsync needs a session on PostgreSQL, not {session.Dialect.GetType().Name}");
            }

            //trasformo ogni colonna in un array da espandere, o in NULL se non ha valori: il suo tipo lo dà la colonna della tabella
            List<ISqlExpression> expressions = [];
            bool hasArray = false;
            for (int i = 0; i < columns.Count; i++)
            {
                //tolgo il cast dai singoli valori, per scriverlo una volta sola sul risultato di unnest
                DbValueExpression? cast = rows.Select(row => row[i]).OfType<DbValueExpression>().FirstOrDefault();
                object?[] values = [.. rows.Select(row => row[i] is DbValueExpression dbValue ? (dbValue.Expression is ValueExpression expression ? expression.Value : dbValue.Expression) : row[i])];
                Type? type = values.FirstOrDefault(value => value != null)?.GetType();
                if (type == null)
                {
                    expressions.Add(SqlExpression.Raw("NULL"));
                    continue;
                }
                if (type.IsArray && type != typeof(byte[]) || typeof(ISqlExpression).IsAssignableFrom(type))
                {
                    throw new NotSupportedException($"The values of the column {columns[i].Name} cannot be read from an array, because they are arrays themselves or SQL expressions: use BulkInsertAsync");
                }

                //uso sempre il tipo nullable, che accetta i NULL e distingue una colonna di byte da un valore binario
                Array array = Array.CreateInstance(type.IsValueType ? typeof(Nullable<>).MakeGenericType(type) : type, values.Length);
                for (int j = 0; j < values.Length; j++)
                {
                    array.SetValue(values[j], j);
                }
                FunctionExpression unnest = SqlExpression.Func("unnest", SqlExpression.Value(array));
                expressions.Add(cast == null ? unnest : new DbValueExpression(unnest, cast.DbTypeName, cast.DbTypeOwnerSchema));
                hasArray = true;
            }

            //senza nessun array conto le righe con una serie di interi
            SelectQuery selectQuery = new SelectQuery().Select([.. expressions]);
            if (!hasArray)
            {
                selectQuery.From(new SelectQuery().Select(SqlExpression.Func("generate_series", SqlExpression.Int(1), SqlExpression.Int(rows.Count))), "source");
            }
            InsertQuery insertQuery = new InsertQuery().Into(crudder.Table).Select(selectQuery, [.. columns]);
            return session.ExecuteAsync(crudder.AddCallerTag(insertQuery, nameof(BulkInsertUnnestAsync)), ct);
        }, cancellationToken);
    }
}
