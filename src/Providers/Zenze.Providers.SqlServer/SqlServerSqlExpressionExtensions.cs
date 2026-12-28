using Zenze.Queries.Expressions;

namespace Zenze.Providers.SqlServer;

/// <summary>
/// Creates the expressions that only SQL Server has
/// </summary>
public static class SqlServerSqlExpressionExtensions
{
    /// <summary>
    /// Provides the SQL Server functions on SqlExpression
    /// </summary>
    extension(SqlExpression)
    {
        /// <summary>
        /// Creates the aggregate that concatenates the texts of a column: <c>STRING_AGG(column, ', ')</c>
        /// </summary>
        /// <param name="columnName">The column name, optionally qualified</param>
        /// <param name="separator">The text between the values</param>
        /// <returns>The expression, to sort with its OrderBy</returns>
        public static StringAggExpression StringAgg(string columnName, string separator) => SqlExpression.StringAgg(SqlExpression.Column(columnName), separator);

        /// <summary>
        /// Creates the aggregate that concatenates the texts of a mapped column or of an expression: <c>STRING_AGG(column, ', ')</c>
        /// </summary>
        /// <param name="expression">The mapped column or the expression</param>
        /// <param name="separator">The text between the values</param>
        /// <returns>The expression, to sort with its OrderBy</returns>
        public static StringAggExpression StringAgg(ISqlExpression expression, string separator) => new(expression, separator);
    }
}
