using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Zenze.Queries;
using Zenze.Queries.Mapping;

namespace Zenze.Providers.MySql;

/// <summary>
/// MySQL optimizer hints, added to <see cref="OptimizerHint"/> as static extension members
/// (e.g. <c>query.AddHint(OptimizerHint.MaxExecutionTime(1000), OptimizerHint.JoinOrder("o", "u"), OptimizerHint.Index("o", "idx_status"))</c>).
/// Tables are referenced by alias, or by name when they have none; a mapped table by its alias or name.
/// Most hints require MySQL 8.0; MySQL ignores, with a warning, a hint it cannot apply.
/// </summary>
public static partial class MySqlOptimizerHints
{
    extension(OptimizerHint)
    {
        /// <summary>
        /// MAX_EXECUTION_TIME(ms): aborts the query after the given time (statement-level, read-only SELECT only)
        /// </summary>
        /// <param name="milliseconds">The time limit in milliseconds, positive</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when the time limit is not positive</exception>
        public static OptimizerHint MaxExecutionTime(int milliseconds) => milliseconds > 0 ? new("MAX_EXECUTION_TIME", milliseconds.ToString(CultureInfo.InvariantCulture), statementLevel: true) : throw new ArgumentOutOfRangeException(nameof(milliseconds), milliseconds, "The time limit must be positive");

        /// <summary>
        /// SET_VAR(variable=value): sets a session variable for this statement only (e.g. <c>SetVar("sort_buffer_size", 16777216)</c>)
        /// </summary>
        /// <param name="variable">The system variable name</param>
        /// <param name="value">The numeric value</param>
        public static OptimizerHint SetVar(string variable, long value) => new("SET_VAR", $"{Variable(variable)}={value.ToString(CultureInfo.InvariantCulture)}", statementLevel: true);

        /// <summary>
        /// SET_VAR(variable=value): sets a session variable for this statement only (e.g. <c>SetVar("optimizer_switch", "index_merge=off")</c>)
        /// </summary>
        /// <param name="variable">The system variable name</param>
        /// <param name="value">The value, written as a string literal or, for ON/OFF and similar keywords, as-is</param>
        public static OptimizerHint SetVar(string variable, string value) => new("SET_VAR", $"{Variable(variable)}={(KeywordRegex().IsMatch(value) ? value : $"'{value.Replace("\\", "\\\\").Replace("'", "''")}'")}", statementLevel: true);

        /// <summary>
        /// RESOURCE_GROUP(name): runs the statement in a resource group (statement-level)
        /// </summary>
        /// <param name="name">The resource group name</param>
        public static OptimizerHint ResourceGroup(string name) => new("RESOURCE_GROUP", Quote(name), statementLevel: true);

        /// <summary>
        /// JOIN_FIXED_ORDER(): joins the tables in the order they appear in the query (like STRAIGHT_JOIN)
        /// </summary>
        public static OptimizerHint JoinFixedOrder() => new("JOIN_FIXED_ORDER");

        /// <summary>
        /// JOIN_ORDER(tables): joins the tables in the given order
        /// </summary>
        /// <param name="tables">The table aliases (or names), at least one</param>
        public static OptimizerHint JoinOrder(params string[] tables) => new("JOIN_ORDER", Tables(tables, required: true));

        /// <summary>
        /// JOIN_ORDER(tables): joins the tables in the given order
        /// </summary>
        /// <param name="tables">The mapped tables, at least one</param>
        public static OptimizerHint JoinOrder(params TableMapBase[] tables) => new("JOIN_ORDER", MapTables(tables, required: true));

        /// <summary>
        /// JOIN_PREFIX(tables): joins the given tables first, in order
        /// </summary>
        /// <param name="tables">The table aliases (or names), at least one</param>
        public static OptimizerHint JoinPrefix(params string[] tables) => new("JOIN_PREFIX", Tables(tables, required: true));

        /// <summary>
        /// JOIN_PREFIX(tables): joins the given tables first, in order
        /// </summary>
        /// <param name="tables">The mapped tables, at least one</param>
        public static OptimizerHint JoinPrefix(params TableMapBase[] tables) => new("JOIN_PREFIX", MapTables(tables, required: true));

        /// <summary>
        /// JOIN_SUFFIX(tables): joins the given tables last, in order
        /// </summary>
        /// <param name="tables">The table aliases (or names), at least one</param>
        public static OptimizerHint JoinSuffix(params string[] tables) => new("JOIN_SUFFIX", Tables(tables, required: true));

        /// <summary>
        /// JOIN_SUFFIX(tables): joins the given tables last, in order
        /// </summary>
        /// <param name="tables">The mapped tables, at least one</param>
        public static OptimizerHint JoinSuffix(params TableMapBase[] tables) => new("JOIN_SUFFIX", MapTables(tables, required: true));

        /// <summary>
        /// BNL(): uses block nested loop / hash join for the tables, all of them
        /// </summary>
        public static OptimizerHint Bnl() => new("BNL");

        /// <summary>
        /// BNL(tables): uses block nested loop / hash join for the tables
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint Bnl(params string[] tables) => new("BNL", Tables(tables, required: false));

        /// <summary>
        /// BNL(tables): uses block nested loop / hash join for the tables
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint Bnl(params TableMapBase[] tables) => new("BNL", MapTables(tables, required: false));

        /// <summary>
        /// NO_BNL(): does not use block nested loop / hash join for the tables, all of them
        /// </summary>
        public static OptimizerHint NoBnl() => new("NO_BNL");

        /// <summary>
        /// NO_BNL(tables): does not use block nested loop / hash join for the tables
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint NoBnl(params string[] tables) => new("NO_BNL", Tables(tables, required: false));

        /// <summary>
        /// NO_BNL(tables): does not use block nested loop / hash join for the tables
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint NoBnl(params TableMapBase[] tables) => new("NO_BNL", MapTables(tables, required: false));

        /// <summary>
        /// BKA(): uses batched key access for the tables, all of them
        /// </summary>
        public static OptimizerHint Bka() => new("BKA");

        /// <summary>
        /// BKA(tables): uses batched key access for the tables
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint Bka(params string[] tables) => new("BKA", Tables(tables, required: false));

        /// <summary>
        /// BKA(tables): uses batched key access for the tables
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint Bka(params TableMapBase[] tables) => new("BKA", MapTables(tables, required: false));

        /// <summary>
        /// NO_BKA(): does not use batched key access for the tables, all of them
        /// </summary>
        public static OptimizerHint NoBka() => new("NO_BKA");

        /// <summary>
        /// NO_BKA(tables): does not use batched key access for the tables
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint NoBka(params string[] tables) => new("NO_BKA", Tables(tables, required: false));

        /// <summary>
        /// NO_BKA(tables): does not use batched key access for the tables
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint NoBka(params TableMapBase[] tables) => new("NO_BKA", MapTables(tables, required: false));

        /// <summary>
        /// MERGE(): merges the derived tables / views into the outer query, all of them
        /// </summary>
        public static OptimizerHint Merge() => new("MERGE");

        /// <summary>
        /// MERGE(tables): merges the derived tables / views into the outer query
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint Merge(params string[] tables) => new("MERGE", Tables(tables, required: false));

        /// <summary>
        /// MERGE(tables): merges the derived tables / views into the outer query
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint Merge(params TableMapBase[] tables) => new("MERGE", MapTables(tables, required: false));

        /// <summary>
        /// NO_MERGE(): materializes the derived tables / views instead of merging them, all of them
        /// </summary>
        public static OptimizerHint NoMerge() => new("NO_MERGE");

        /// <summary>
        /// NO_MERGE(tables): materializes the derived tables / views instead of merging them
        /// </summary>
        /// <param name="tables">The table aliases (or names)</param>
        public static OptimizerHint NoMerge(params string[] tables) => new("NO_MERGE", Tables(tables, required: false));

        /// <summary>
        /// NO_MERGE(tables): materializes the derived tables / views instead of merging them
        /// </summary>
        /// <param name="tables">The mapped tables</param>
        public static OptimizerHint NoMerge(params TableMapBase[] tables) => new("NO_MERGE", MapTables(tables, required: false));

        /// <summary>
        /// INDEX(table [indexes]): uses only the given indexes of the table, for every purpose (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint Index(string table, params string[] indexes) => new("INDEX", TableIndexes(table, indexes));

        /// <summary>
        /// INDEX(table [indexes]): uses only the given indexes of the table, for every purpose (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint Index(TableMapBase table, params string[] indexes) => new("INDEX", MapTableIndexes(table, indexes));

        /// <summary>
        /// NO_INDEX(table [indexes]): does not use the given indexes of the table (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoIndex(string table, params string[] indexes) => new("NO_INDEX", TableIndexes(table, indexes));

        /// <summary>
        /// NO_INDEX(table [indexes]): does not use the given indexes of the table (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoIndex(TableMapBase table, params string[] indexes) => new("NO_INDEX", MapTableIndexes(table, indexes));

        /// <summary>
        /// JOIN_INDEX(table [indexes]): uses the given indexes for row access and joins (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint JoinIndex(string table, params string[] indexes) => new("JOIN_INDEX", TableIndexes(table, indexes));

        /// <summary>
        /// JOIN_INDEX(table [indexes]): uses the given indexes for row access and joins (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint JoinIndex(TableMapBase table, params string[] indexes) => new("JOIN_INDEX", MapTableIndexes(table, indexes));

        /// <summary>
        /// NO_JOIN_INDEX(table [indexes]): does not use the given indexes for row access and joins (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoJoinIndex(string table, params string[] indexes) => new("NO_JOIN_INDEX", TableIndexes(table, indexes));

        /// <summary>
        /// NO_JOIN_INDEX(table [indexes]): does not use the given indexes for row access and joins (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoJoinIndex(TableMapBase table, params string[] indexes) => new("NO_JOIN_INDEX", MapTableIndexes(table, indexes));

        /// <summary>
        /// GROUP_INDEX(table [indexes]): uses the given indexes for GROUP BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint GroupIndex(string table, params string[] indexes) => new("GROUP_INDEX", TableIndexes(table, indexes));

        /// <summary>
        /// GROUP_INDEX(table [indexes]): uses the given indexes for GROUP BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint GroupIndex(TableMapBase table, params string[] indexes) => new("GROUP_INDEX", MapTableIndexes(table, indexes));

        /// <summary>
        /// NO_GROUP_INDEX(table [indexes]): does not use the given indexes for GROUP BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoGroupIndex(string table, params string[] indexes) => new("NO_GROUP_INDEX", TableIndexes(table, indexes));

        /// <summary>
        /// NO_GROUP_INDEX(table [indexes]): does not use the given indexes for GROUP BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoGroupIndex(TableMapBase table, params string[] indexes) => new("NO_GROUP_INDEX", MapTableIndexes(table, indexes));

        /// <summary>
        /// ORDER_INDEX(table [indexes]): uses the given indexes for ORDER BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint OrderIndex(string table, params string[] indexes) => new("ORDER_INDEX", TableIndexes(table, indexes));

        /// <summary>
        /// ORDER_INDEX(table [indexes]): uses the given indexes for ORDER BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint OrderIndex(TableMapBase table, params string[] indexes) => new("ORDER_INDEX", MapTableIndexes(table, indexes));

        /// <summary>
        /// NO_ORDER_INDEX(table [indexes]): does not use the given indexes for ORDER BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoOrderIndex(string table, params string[] indexes) => new("NO_ORDER_INDEX", TableIndexes(table, indexes));

        /// <summary>
        /// NO_ORDER_INDEX(table [indexes]): does not use the given indexes for ORDER BY (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoOrderIndex(TableMapBase table, params string[] indexes) => new("NO_ORDER_INDEX", MapTableIndexes(table, indexes));

        /// <summary>
        /// SKIP_SCAN(table [indexes]): uses the skip scan access method on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint SkipScan(string table, params string[] indexes) => new("SKIP_SCAN", TableIndexes(table, indexes));

        /// <summary>
        /// SKIP_SCAN(table [indexes]): uses the skip scan access method on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint SkipScan(TableMapBase table, params string[] indexes) => new("SKIP_SCAN", MapTableIndexes(table, indexes));

        /// <summary>
        /// NO_SKIP_SCAN(table [indexes]): does not use the skip scan access method (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoSkipScan(string table, params string[] indexes) => new("NO_SKIP_SCAN", TableIndexes(table, indexes));

        /// <summary>
        /// NO_SKIP_SCAN(table [indexes]): does not use the skip scan access method (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoSkipScan(TableMapBase table, params string[] indexes) => new("NO_SKIP_SCAN", MapTableIndexes(table, indexes));

        /// <summary>
        /// MRR(table [indexes]): uses multi-range read on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint Mrr(string table, params string[] indexes) => new("MRR", TableIndexes(table, indexes));

        /// <summary>
        /// MRR(table [indexes]): uses multi-range read on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint Mrr(TableMapBase table, params string[] indexes) => new("MRR", MapTableIndexes(table, indexes));

        /// <summary>
        /// NO_MRR(table [indexes]): does not use multi-range read (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoMrr(string table, params string[] indexes) => new("NO_MRR", TableIndexes(table, indexes));

        /// <summary>
        /// NO_MRR(table [indexes]): does not use multi-range read (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoMrr(TableMapBase table, params string[] indexes) => new("NO_MRR", MapTableIndexes(table, indexes));

        /// <summary>
        /// NO_ICP(table [indexes]): does not use index condition pushdown (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoIcp(string table, params string[] indexes) => new("NO_ICP", TableIndexes(table, indexes));

        /// <summary>
        /// NO_ICP(table [indexes]): does not use index condition pushdown (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoIcp(TableMapBase table, params string[] indexes) => new("NO_ICP", MapTableIndexes(table, indexes));

        /// <summary>
        /// NO_RANGE_OPTIMIZATION(table [indexes]): does not use range access on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The table alias (or name)</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoRangeOptimization(string table, params string[] indexes) => new("NO_RANGE_OPTIMIZATION", TableIndexes(table, indexes));

        /// <summary>
        /// NO_RANGE_OPTIMIZATION(table [indexes]): does not use range access on the given indexes (all its indexes if none is given)
        /// </summary>
        /// <param name="table">The mapped table</param>
        /// <param name="indexes">The index names</param>
        public static OptimizerHint NoRangeOptimization(TableMapBase table, params string[] indexes) => new("NO_RANGE_OPTIMIZATION", MapTableIndexes(table, indexes));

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
    /// The reference of a mapped table: its alias or, if it has none, its name
    /// </summary>
    private static string Ref(TableMapBase table) => table.GetAlias() is { } alias && !String.IsNullOrWhiteSpace(alias) ? alias : table.GetName();

    /// <summary>
    /// The list of mapped tables, whose references are read when the query is built; at least one when required, checked at once
    /// </summary>
    private static Func<string> MapTables(TableMapBase[] tables, bool required)
    {
        if (required && tables.Length == 0) throw new ArgumentException("At least one table is required", nameof(tables));
        return () => Tables([.. tables.Select(Ref)], required);
    }

    /// <summary>
    /// A mapped table with optional indexes, whose reference is read when the query is built; the index names are checked at once
    /// </summary>
    private static Func<string> MapTableIndexes(TableMapBase table, string[] indexes)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (indexes.Any(String.IsNullOrWhiteSpace)) throw new ArgumentException("Index names cannot be empty", nameof(indexes));
        return () => TableIndexes(Ref(table), indexes);
    }

    /// <summary>
    /// A list of tables: <c>`a`, `b`</c>
    /// </summary>
    private static string Tables(string[] tables, bool required)
    {
        if (required && tables.Length == 0) throw new ArgumentException("At least one table is required", nameof(tables));
        return string.Join(", ", tables.Select(Quote));
    }

    /// <summary>
    /// A table with optional indexes: <c>`t` `idx_a`, `idx_b`</c>
    /// </summary>
    private static string TableIndexes(string table, string[] indexes) => indexes.Length == 0 ? Quote(table) : $"{Quote(table)} {string.Join(", ", indexes.Select(Quote))}";

    /// <summary>
    /// A system variable name, checked: letters, digits and underscores
    /// </summary>
    private static string Variable(string variable) => VariableRegex().IsMatch(variable) ? variable : throw new ArgumentException($"'{variable}' is not a valid system variable name", nameof(variable));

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
