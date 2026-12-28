using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Zenze.Queries.Mapping;
using Zenze.Queries.Modifiers;

namespace Zenze.Providers.MySql;

/// <summary>
/// Provides MySQL optimizer hints, added to <see cref="OptimizerHint"/> as static extension members
/// (e.g. <c>query.AddHint(OptimizerHint.MaxExecutionTime(1000), OptimizerHint.JoinOrder("o", "u"), OptimizerHint.Index("o", "idx_status"))</c>).
/// Tables are referenced by alias, or by name when they have none; a mapped table by its alias or name.
/// Most hints require MySQL 8.0; MySQL ignores, with a warning, a hint it cannot apply.
/// </summary>
public static partial class MySqlOptimizerHintExtensions
{
    /// <summary>
    /// Provides the MySQL and MariaDB optimizer hints on OptimizerHint
    /// </summary>
    extension(OptimizerHint)
    {
        /// <summary>
        /// Creates MAX_EXECUTION_TIME(ms): aborts the query after the given time (statement-level, read-only SELECT only)
        /// </summary>
        /// <param name="milliseconds">The time limit in milliseconds, positive</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the time limit is not positive</exception>
        public static OptimizerHint MaxExecutionTime(int milliseconds) => milliseconds > 0 ? new("MAX_EXECUTION_TIME", milliseconds.ToString(CultureInfo.InvariantCulture), statementLevel: true) : throw new ArgumentOutOfRangeException(nameof(milliseconds), milliseconds, "The time limit must be positive");

        /// <summary>
        /// Creates SET_VAR(variable=value): sets a session variable for this statement only (e.g. <c>SetVar("sort_buffer_size", 16777216)</c>)
        /// </summary>
        /// <param name="variable">The system variable name</param>
        /// <param name="value">The numeric value</param>
        public static OptimizerHint SetVar(string variable, long value) => new("SET_VAR", $"{CheckVariable(variable)}={value.ToString(CultureInfo.InvariantCulture)}", statementLevel: true);

        /// <summary>
        /// Creates SET_VAR(variable=value): sets a session variable for this statement only (e.g. <c>SetVar("optimizer_switch", "index_merge=off")</c>)
        /// </summary>
        /// <param name="variable">The system variable name</param>
        /// <param name="value">The value, written as a string literal or, for ON/OFF and similar keywords, as-is</param>
        public static OptimizerHint SetVar(string variable, string value) => new("SET_VAR", $"{CheckVariable(variable)}={(KeywordRegex().IsMatch(value) ? value : $"'{value.Replace("\\", "\\\\").Replace("'", "''")}'")}", statementLevel: true);

        /// <summary>
        /// Creates RESOURCE_GROUP(name): runs the statement in a resource group (statement-level)
        /// </summary>
        /// <param name="name">The resource group name</param>
        public static OptimizerHint ResourceGroup(string name) => new("RESOURCE_GROUP", Quote(name), statementLevel: true);

        /// <summary>
        /// Creates JOIN_FIXED_ORDER(): joins the tables in the order they appear in the query (like STRAIGHT_JOIN)
        /// </summary>
        public static OptimizerHint JoinFixedOrder() => new("JOIN_FIXED_ORDER");

        /// <summary>
        /// Creates JOIN_ORDER(tables): joins the tables in the given order
        /// </summary>
        /// <param name="tables">The table aliases (or names), at least one</param>
        public static OptimizerHint JoinOrder(params string[] tables) => new("JOIN_ORDER", CreateTableList(tables, required: true));

        /// <summary>
        /// Creates JOIN_ORDER(tables): joins the tables in the given order
        /// </summary>
        /// <param name="tables">The mapped tables, at least one</param>
        public static OptimizerHint JoinOrder(params TableMapBase[] tables) => new("JOIN_ORDER", CreateMappedTableList(tables, required: true));

        /// <summary>
        /// Creates JOIN_PREFIX(tables): joins the given tables first, in order
        /// </summary>
        /// <param name="tables">The table aliases (or names), at least one</param>
        public static OptimizerHint JoinPrefix(params string[] tables) => new("JOIN_PREFIX", CreateTableList(tables, required: true));

        /// <summary>
        /// Creates JOIN_PREFIX(tables): joins the given tables first, in order
        /// </summary>
        /// <param name="tables">The mapped tables, at least one</param>
        public static OptimizerHint JoinPrefix(params TableMapBase[] tables) => new("JOIN_PREFIX", CreateMappedTableList(tables, required: true));

        /// <summary>
        /// Creates JOIN_SUFFIX(tables): joins the given tables last, in order
        /// </summary>
        /// <param name="tables">The table aliases (or names), at least one</param>
        public static OptimizerHint JoinSuffix(params string[] tables) => new("JOIN_SUFFIX", CreateTableList(tables, required: true));

        /// <summary>
        /// Creates JOIN_SUFFIX(tables): joins the given tables last, in order
        /// </summary>
        /// <param name="tables">The mapped tables, at least one</param>
        public static OptimizerHint JoinSuffix(params TableMapBase[] tables) => new("JOIN_SUFFIX", CreateMappedTableList(tables, required: true));

        /// <summary>
        /// Creates BNL(): uses block nested loop / hash join for the tables, all of them
        /// </summary>
        public static OptimizerHint Bnl() => new("BNL");

        /// <summary>
        /// Creates BNL(tables): uses block nested loop / hash join for the tables
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint Bnl(params string[] tables) => new("BNL", CreateTableList(tables, required: false));

        /// <summary>
        /// Creates BNL(tables): uses block nested loop / hash join for the tables
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint Bnl(params TableMapBase[] tables) => new("BNL", CreateMappedTableList(tables, required: false));

        /// <summary>
        /// Creates NO_BNL(): does not use block nested loop / hash join for the tables, all of them
        /// </summary>
        public static OptimizerHint NoBnl() => new("NO_BNL");

        /// <summary>
        /// Creates NO_BNL(tables): does not use block nested loop / hash join for the tables
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint NoBnl(params string[] tables) => new("NO_BNL", CreateTableList(tables, required: false));

        /// <summary>
        /// Creates NO_BNL(tables): does not use block nested loop / hash join for the tables
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint NoBnl(params TableMapBase[] tables) => new("NO_BNL", CreateMappedTableList(tables, required: false));

        /// <summary>
        /// Creates BKA(): uses batched key access for the tables, all of them
        /// </summary>
        public static OptimizerHint Bka() => new("BKA");

        /// <summary>
        /// Creates BKA(tables): uses batched key access for the tables
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint Bka(params string[] tables) => new("BKA", CreateTableList(tables, required: false));

        /// <summary>
        /// Creates BKA(tables): uses batched key access for the tables
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint Bka(params TableMapBase[] tables) => new("BKA", CreateMappedTableList(tables, required: false));

        /// <summary>
        /// Creates NO_BKA(): does not use batched key access for the tables, all of them
        /// </summary>
        public static OptimizerHint NoBka() => new("NO_BKA");

        /// <summary>
        /// Creates NO_BKA(tables): does not use batched key access for the tables
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint NoBka(params string[] tables) => new("NO_BKA", CreateTableList(tables, required: false));

        /// <summary>
        /// Creates NO_BKA(tables): does not use batched key access for the tables
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint NoBka(params TableMapBase[] tables) => new("NO_BKA", CreateMappedTableList(tables, required: false));

        /// <summary>
        /// Creates MERGE(): merges the derived tables / views into the outer query, all of them
        /// </summary>
        public static OptimizerHint Merge() => new("MERGE");

        /// <summary>
        /// Creates MERGE(tables): merges the derived tables / views into the outer query
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint Merge(params string[] tables) => new("MERGE", CreateTableList(tables, required: false));

        /// <summary>
        /// Creates MERGE(tables): merges the derived tables / views into the outer query
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint Merge(params TableMapBase[] tables) => new("MERGE", CreateMappedTableList(tables, required: false));

        /// <summary>
        /// Creates NO_MERGE(): materializes the derived tables / views instead of merging them, all of them
        /// </summary>
        public static OptimizerHint NoMerge() => new("NO_MERGE");

        /// <summary>
        /// Creates NO_MERGE(tables): materializes the derived tables / views instead of merging them
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint NoMerge(params string[] tables) => new("NO_MERGE", CreateTableList(tables, required: false));

        /// <summary>
        /// Creates NO_MERGE(tables): materializes the derived tables / views instead of merging them
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint NoMerge(params TableMapBase[] tables) => new("NO_MERGE", CreateMappedTableList(tables, required: false));

        /// <summary>
        /// Creates INDEX(table [indexes]): uses only the given indexes of the table, for every purpose (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint Index(string table, params string[] indexes) => new("INDEX", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates INDEX(table [indexes]): uses only the given indexes of the table, for every purpose (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint Index(TableMapBase table, params string[] indexes) => new("INDEX", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_INDEX(table [indexes]): does not use the given indexes of the table (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoIndex(string table, params string[] indexes) => new("NO_INDEX", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_INDEX(table [indexes]): does not use the given indexes of the table (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoIndex(TableMapBase table, params string[] indexes) => new("NO_INDEX", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates JOIN_INDEX(table [indexes]): uses the given indexes for row access and joins (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint JoinIndex(string table, params string[] indexes) => new("JOIN_INDEX", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates JOIN_INDEX(table [indexes]): uses the given indexes for row access and joins (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint JoinIndex(TableMapBase table, params string[] indexes) => new("JOIN_INDEX", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_JOIN_INDEX(table [indexes]): does not use the given indexes for row access and joins (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoJoinIndex(string table, params string[] indexes) => new("NO_JOIN_INDEX", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_JOIN_INDEX(table [indexes]): does not use the given indexes for row access and joins (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoJoinIndex(TableMapBase table, params string[] indexes) => new("NO_JOIN_INDEX", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates GROUP_INDEX(table [indexes]): uses the given indexes for GROUP BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint GroupIndex(string table, params string[] indexes) => new("GROUP_INDEX", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates GROUP_INDEX(table [indexes]): uses the given indexes for GROUP BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint GroupIndex(TableMapBase table, params string[] indexes) => new("GROUP_INDEX", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_GROUP_INDEX(table [indexes]): does not use the given indexes for GROUP BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoGroupIndex(string table, params string[] indexes) => new("NO_GROUP_INDEX", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_GROUP_INDEX(table [indexes]): does not use the given indexes for GROUP BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoGroupIndex(TableMapBase table, params string[] indexes) => new("NO_GROUP_INDEX", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates ORDER_INDEX(table [indexes]): uses the given indexes for ORDER BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint OrderIndex(string table, params string[] indexes) => new("ORDER_INDEX", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates ORDER_INDEX(table [indexes]): uses the given indexes for ORDER BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint OrderIndex(TableMapBase table, params string[] indexes) => new("ORDER_INDEX", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_ORDER_INDEX(table [indexes]): does not use the given indexes for ORDER BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoOrderIndex(string table, params string[] indexes) => new("NO_ORDER_INDEX", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_ORDER_INDEX(table [indexes]): does not use the given indexes for ORDER BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoOrderIndex(TableMapBase table, params string[] indexes) => new("NO_ORDER_INDEX", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates SKIP_SCAN(table [indexes]): uses the skip scan access method on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint SkipScan(string table, params string[] indexes) => new("SKIP_SCAN", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates SKIP_SCAN(table [indexes]): uses the skip scan access method on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint SkipScan(TableMapBase table, params string[] indexes) => new("SKIP_SCAN", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_SKIP_SCAN(table [indexes]): does not use the skip scan access method (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoSkipScan(string table, params string[] indexes) => new("NO_SKIP_SCAN", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_SKIP_SCAN(table [indexes]): does not use the skip scan access method (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoSkipScan(TableMapBase table, params string[] indexes) => new("NO_SKIP_SCAN", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates MRR(table [indexes]): uses multi-range read on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint Mrr(string table, params string[] indexes) => new("MRR", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates MRR(table [indexes]): uses multi-range read on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint Mrr(TableMapBase table, params string[] indexes) => new("MRR", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_MRR(table [indexes]): does not use multi-range read (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoMrr(string table, params string[] indexes) => new("NO_MRR", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_MRR(table [indexes]): does not use multi-range read (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoMrr(TableMapBase table, params string[] indexes) => new("NO_MRR", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_ICP(table [indexes]): does not use index condition pushdown (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoIcp(string table, params string[] indexes) => new("NO_ICP", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_ICP(table [indexes]): does not use index condition pushdown (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoIcp(TableMapBase table, params string[] indexes) => new("NO_ICP", CreateMappedTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_RANGE_OPTIMIZATION(table [indexes]): does not use range access on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoRangeOptimization(string table, params string[] indexes) => new("NO_RANGE_OPTIMIZATION", CreateTableIndexList(table, indexes));

        /// <summary>
        /// Creates NO_RANGE_OPTIMIZATION(table [indexes]): does not use range access on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoRangeOptimization(TableMapBase table, params string[] indexes) => new("NO_RANGE_OPTIMIZATION", CreateMappedTableIndexList(table, indexes));
    }

    /// <summary>
    /// Quotes an identifier with backticks
    /// </summary>
    private static string Quote(string identifier)
    {
        if (String.IsNullOrWhiteSpace(identifier)) throw new ArgumentException("Identifiers in optimizer hints cannot be empty", nameof(identifier));
        return $"`{identifier.Replace("`", "``")}`";
    }

    /// <summary>
    /// Gets the reference of a mapped table: its alias or, if it has none, its name
    /// </summary>
    private static string GetReference(TableMapBase table) => table.GetAlias() is { } alias && !String.IsNullOrWhiteSpace(alias) ? alias : table.GetName();

    /// <summary>
    /// Creates the list of mapped tables, whose references are read when the query is built; at least one when required, checked at once
    /// </summary>
    private static Func<string> CreateMappedTableList(TableMapBase[] tables, bool required)
    {
        if (required && tables.Length == 0) throw new ArgumentException("At least one table is required", nameof(tables));
        return () => CreateTableList([.. tables.Select(GetReference)], required);
    }

    /// <summary>
    /// Creates the hint argument of a mapped table with optional indexes, whose reference is read when the query is built; the index names are checked at once
    /// </summary>
    private static Func<string> CreateMappedTableIndexList(TableMapBase table, string[] indexes)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (indexes.Any(String.IsNullOrWhiteSpace)) throw new ArgumentException("Index names cannot be empty", nameof(indexes));
        return () => CreateTableIndexList(GetReference(table), indexes);
    }

    /// <summary>
    /// Gets the list of the tables: <c>`a`, `b`</c>
    /// </summary>
    private static string CreateTableList(string[] tables, bool required)
    {
        if (required && tables.Length == 0) throw new ArgumentException("At least one table is required", nameof(tables));
        return string.Join(", ", tables.Select(Quote));
    }

    /// <summary>
    /// Gets a table with optional indexes: <c>`t` `idx_a`, `idx_b`</c>
    /// </summary>
    private static string CreateTableIndexList(string table, string[] indexes) => indexes.Length == 0 ? Quote(table) : $"{Quote(table)} {string.Join(", ", indexes.Select(Quote))}";

    /// <summary>
    /// Gets a system variable name, checked: letters, digits and underscores
    /// </summary>
    private static string CheckVariable(string variable) => VariableRegex().IsMatch(variable) ? variable : throw new ArgumentException($"'{variable}' is not a valid system variable name", nameof(variable));

    /// <summary>
    /// Matches a system variable name
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex VariableRegex();

    /// <summary>
    /// Matches the keywords written as-is in SET_VAR
    /// </summary>
    [GeneratedRegex(@"^(ON|OFF|DEFAULT|TRUE|FALSE)$", RegexOptions.IgnoreCase)]
    private static partial Regex KeywordRegex();
}
