using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Zenze.Benchmarks;

/// <summary>
/// Runs the operations of the benchmarks written the way EF Core is tuned in production: the context comes from a pool and the reads are compiled queries, so the LINQ is translated once
/// </summary>
public static class TunedEf
{
    /// <summary>
    /// Holds the compiled query of one row by key
    /// </summary>
    private static readonly Func<BenchContext, int, Task<Row?>> _oneRow = EF.CompileAsyncQuery((BenchContext context, int id) => context.Rows.AsNoTracking().FirstOrDefault(r => r.Id == id));

    /// <summary>
    /// Holds the compiled query of the rows up to a key
    /// </summary>
    private static readonly Func<BenchContext, int, IAsyncEnumerable<Row>> _upTo = EF.CompileAsyncQuery<BenchContext, int, Row>((context, max) => context.Rows.AsNoTracking().Where(r => r.Id <= max).OrderBy(r => r.Id));

    /// <summary>
    /// Holds the compiled query of all the rows
    /// </summary>
    private static readonly Func<BenchContext, IAsyncEnumerable<Row>> _all = EF.CompileAsyncQuery<BenchContext, Row>((context) => context.Rows.AsNoTracking().OrderBy(r => r.Id));

    /// <summary>
    /// Holds the compiled query of a row by key that tracks it
    /// </summary>
    private static readonly Func<BenchContext, int, Task<Row>> _tracked = EF.CompileAsyncQuery((BenchContext context, int id) => context.Rows.Single(r => r.Id == id));

    /// <summary>
    /// Reads one row by key
    /// </summary>
    public static Task<Row?> OneRowAsync(BenchContext context, int id) => _oneRow(context, id);

    /// <summary>
    /// Reads the rows up to a key
    /// </summary>
    public static async Task<List<Row>> UpToAsync(BenchContext context, int max)
    {
        List<Row> rows = [];
        await foreach (Row row in _upTo(context, max))
        {
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>
    /// Reads all the rows
    /// </summary>
    public static async Task<List<Row>> AllAsync(BenchContext context)
    {
        List<Row> rows = [];
        await foreach (Row row in _all(context))
        {
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>
    /// Inserts a row and returns its key
    /// </summary>
    public static async Task<int> InsertAsync(BenchContext context, string name)
    {
        Row row = new() { Name = name, Notes = "x", CreatedAt = new DateTime(2026, 1, 1) };
        context.Rows.Add(row);
        await context.SaveChangesAsync();
        return row.Id;
    }

    /// <summary>
    /// Reads a row, changes the notes and saves it
    /// </summary>
    public static async Task<int> UpdateAsync(BenchContext context, int id, string notes)
    {
        Row row = await _tracked(context, id);
        row.Notes = notes;
        return await context.SaveChangesAsync();
    }
}
