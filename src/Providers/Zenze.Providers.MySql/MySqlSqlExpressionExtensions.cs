using Zenze.Queries.Expressions;

namespace Zenze.Providers.MySql;

/// <summary>
/// Provides MySQL-specific functions, added to <see cref="SqlExpression"/> as static extension members:
/// they are called like the standard ones (e.g. <c>SqlExpression.JsonExtract("u.data", "$.city")</c>)
/// </summary>
public static class MySqlSqlExpressionExtensions
{
    /// <summary>
    /// Provides the MySQL and MariaDB functions on SqlExpression
    /// </summary>
    extension(SqlExpression)
    {
        /// <summary>
        /// Creates JSON_EXTRACT(column, path): the value at a path of a JSON document
        /// </summary>
        /// <param name="columnName">The column name, optionally qualified</param>
        /// <param name="path">The JSON path (e.g. "$.address.city"), written as a parameter</param>
        public static FunctionExpression JsonExtract(string columnName, string path) => SqlExpression.JsonExtract(SqlExpression.Column(columnName), path);

        /// <summary>
        /// Creates JSON_EXTRACT(expression, path): the value at a path of a JSON document
        /// </summary>
        /// <param name="argument">A mapped column or an expression</param>
        /// <param name="path">The JSON path (e.g. "$.address.city"), written as a parameter</param>
        public static FunctionExpression JsonExtract(ISqlExpression argument, string path) => new FunctionExpression("JSON_EXTRACT", [argument, SqlExpression.Value(path)]);

        /// <summary>
        /// Creates DATE_FORMAT(column, format): a date formatted as a string
        /// </summary>
        /// <param name="columnName">The column name, optionally qualified</param>
        /// <param name="format">The format (e.g. "%Y-%m"), written as a parameter</param>
        public static FunctionExpression DateFormat(string columnName, string format) => SqlExpression.DateFormat(SqlExpression.Column(columnName), format);

        /// <summary>
        /// Creates DATE_FORMAT(expression, format): a date formatted as a string
        /// </summary>
        /// <param name="argument">A mapped column or an expression</param>
        /// <param name="format">The format (e.g. "%Y-%m"), written as a parameter</param>
        public static FunctionExpression DateFormat(ISqlExpression argument, string format) => new FunctionExpression("DATE_FORMAT", [argument, SqlExpression.Value(format)]);

        /// <summary>
        /// Creates GROUP_CONCAT(column): the values of the group concatenated in a string
        /// (e.g. <c>GroupConcat("p.name", distinct: true).OrderBy("p.name").Separator(", ")</c>)
        /// </summary>
        /// <param name="columnName">The column name, optionally qualified</param>
        /// <param name="distinct">Whether to concatenate only distinct values</param>
        public static GroupConcatExpression GroupConcat(string columnName, bool distinct = false) => new(SqlExpression.Column(columnName), distinct);

        /// <summary>
        /// Creates GROUP_CONCAT(expression): the values of the group concatenated in a string
        /// </summary>
        /// <param name="argument">A mapped column or an expression</param>
        /// <param name="distinct">Whether to concatenate only distinct values</param>
        public static GroupConcatExpression GroupConcat(ISqlExpression argument, bool distinct = false) => new(argument, distinct);
    }
}
