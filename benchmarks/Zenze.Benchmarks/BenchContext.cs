using System;
using Microsoft.EntityFrameworkCore;
using Zenze.TestFixtures;

namespace Zenze.Benchmarks;

/// <summary>
/// Maps the EF Core context of the benchmarks on the benchmark table
/// </summary>
/// <param name="options">The options, with the provider and the connection</param>
public sealed class BenchContext(DbContextOptions<BenchContext> options) : DbContext(options)
{
    /// <summary>
    /// Gets the rows
    /// </summary>
    public DbSet<Row> Rows => Set<Row>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder model)
    {
        string provider = Database.ProviderName?.Contains("Npgsql") == true ? "postgres" : Database.ProviderName?.Contains("Sqlite") == true ? "sqlite" : Database.ProviderName?.Contains("SqlServer") == true ? "sqlserver" : "mysql";
        model.Entity<Row>(row =>
        {
            row.ToTable("template");
            row.Property(r => r.Id).HasColumnName("id");
            row.Property(r => r.Name).HasColumnName("name");
            row.Property(r => r.Notes).HasColumnName("notes");
            row.Property(r => r.CreatedAt).HasColumnName("created_at");
            row.Property(r => r.Status).HasColumnName("status").HasConversion(v => v.ToString().ToLowerInvariant(), v => Enum.Parse<FixtureEnums.Status>(v, true)).HasDefaultValue(FixtureEnums.Status.Draft);
            row.Property(r => r.UpdatedAt).HasColumnName("updated_at").HasDefaultValueSql(provider == "postgres" ? "now()" : provider == "sqlserver" ? "SYSDATETIME()" : "CURRENT_TIMESTAMP");
            row.Property(r => r.NameLength).HasColumnName("name_length").HasComputedColumnSql(provider == "sqlite" ? "length(name)" : provider == "sqlserver" ? "LEN(name)" : "char_length(name)", true);
            if (provider == "postgres")
            {
                row.Property(r => r.CreatedAt).HasColumnType("timestamp without time zone");
                row.Property(r => r.UpdatedAt).HasColumnType("timestamp without time zone");
            }
        });
    }
}
