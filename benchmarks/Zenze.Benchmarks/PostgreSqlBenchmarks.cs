using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using Testcontainers.PostgreSql;
using Zenze.Orm;
using Zenze.Providers.PostgreSql;
using Zenze.Queries.Clauses;
using Zenze.Queries.Predicates;
using Zenze.Queries.Sessions;
using Zenze.TestFixtures;

namespace Zenze.Benchmarks;

/// <summary>
/// Compares Zenze, Dapper, EF Core and plain ADO.NET on the same PostgreSQL table: every operation opens its own session, as a web request does
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class PostgreSqlBenchmarks
{
    /// <summary>
    /// Holds the columns of the table in the order the readers by hand expect
    /// </summary>
    private const string COLUMNS = "id, name, notes, created_at, status, updated_at, name_length";

    /// <summary>
    /// Holds the container of the database server, started by the setup
    /// </summary>
    private PostgreSqlContainer? _container;

    /// <summary>
    /// Holds the value of <see cref="DataSource"/>
    /// </summary>
    private NpgsqlDataSource? _source;

    /// <summary>
    /// Gets the data source of the database, created by the setup
    /// </summary>
    private NpgsqlDataSource DataSource => _source ?? throw new InvalidOperationException("The setup has not run");

    /// <summary>
    /// Holds the number that makes each name inserted unique
    /// </summary>
    private int _counter;

    /// <summary>
    /// Holds the value of <see cref="Pool"/>
    /// </summary>
    private PooledDbContextFactory<BenchContext>? _pooledFactory;

    /// <summary>
    /// Gets the pool of EF Core contexts, created by the setup
    /// </summary>
    private PooledDbContextFactory<BenchContext> Pool => _pooledFactory ?? throw new InvalidOperationException("The setup has not run");

    /// <summary>
    /// Starts the server in Docker, or uses the one in the ZENZE_BENCH_POSTGRESQL connection string, and fills the table with 10000 rows
    /// </summary>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        string? connectionString = Environment.GetEnvironmentVariable("ZENZE_BENCH_POSTGRESQL");
        if (connectionString == null)
        {
            _container = new PostgreSqlBuilder("postgres:18").Build();
            await _container.StartAsync();
            connectionString = _container.GetConnectionString();
        }
        _source = NpgsqlDataSource.Create(connectionString);
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        await new NpgsqlCommand("DROP TABLE IF EXISTS template; CREATE TABLE template (id SERIAL PRIMARY KEY, name VARCHAR(50) NOT NULL, notes VARCHAR(200) NULL, created_at TIMESTAMP NOT NULL, status VARCHAR(20) NOT NULL DEFAULT 'draft', updated_at TIMESTAMP NOT NULL DEFAULT now(), name_length INT GENERATED ALWAYS AS (char_length(name)) STORED);"
            + "INSERT INTO template (name, notes, created_at) SELECT 'name' || g, 'some notes ' || g, TIMESTAMP '2026-01-01' + g * INTERVAL '1 minute' FROM generate_series(1, 10000) g; ANALYZE template;", connection).ExecuteNonQueryAsync();
        _pooledFactory = new PooledDbContextFactory<BenchContext>(CreateOptions());
    }

    /// <summary>
    /// Stops the server started by the setup
    /// </summary>
    [GlobalCleanup]
    public async Task CleanupAsync()
    {
        await DataSource.DisposeAsync();
        if (_container != null) await _container.DisposeAsync();
    }

    /// <summary>
    /// Reads one row by key with Zenze
    /// </summary>
    [Benchmark(Baseline = true), BenchmarkCategory("OneRow")]
    public async Task<FixtureEntity?> OneRow_ZenzeAsync()
    {
        await using QuerySession session = new(DataSource, PostgreSqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        return await crudder.SelectByPrimaryKeyAsync(5000);
    }

    /// <summary>
    /// Reads one row by key with Dapper
    /// </summary>
    [Benchmark, BenchmarkCategory("OneRow")]
    public async Task<Row?> OneRow_DapperAsync()
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        return await connection.QuerySingleOrDefaultAsync<Row>($"SELECT id AS Id, name AS Name, notes AS Notes, created_at AS CreatedAt, status AS Status, updated_at AS UpdatedAt, name_length AS NameLength FROM template WHERE id = @id", new { id = 5000 });
    }

    /// <summary>
    /// Reads one row by key with EF Core, without tracking
    /// </summary>
    [Benchmark, BenchmarkCategory("OneRow")]
    public async Task<Row?> OneRow_EfCoreAsync()
    {
        await using BenchContext context = new(CreateOptions());
        return await context.Rows.AsNoTracking().FirstOrDefaultAsync(r => r.Id == 5000);
    }

    /// <summary>
    /// Reads one row by key with ADO.NET
    /// </summary>
    [Benchmark, BenchmarkCategory("OneRow")]
    public async Task<Row?> OneRow_AdoAsync()
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        await using NpgsqlCommand command = new($"SELECT {COLUMNS} FROM template WHERE id = $1", connection);
        command.Parameters.AddWithValue(5000);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadRow(reader) : null;
    }

    /// <summary>
    /// Reads one hundred rows with Zenze
    /// </summary>
    [Benchmark(Baseline = true), BenchmarkCategory("Hundred")]
    public async Task<List<FixtureEntity>> Hundred_ZenzeAsync()
    {
        await using QuerySession session = new(DataSource, PostgreSqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        PredicateCollection where = new PredicateCollection().AddComparison(crudder.Table.Id, 100, Operator.LessThanOrEqual);
        return await crudder.SelectWhereAsync(where, orderBy: [(crudder.Table.Id, SortDirection.Ascending)]);
    }

    /// <summary>
    /// Reads one hundred rows with Dapper
    /// </summary>
    [Benchmark, BenchmarkCategory("Hundred")]
    public async Task<List<Row>> Hundred_DapperAsync()
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<Row>("SELECT id AS Id, name AS Name, notes AS Notes, created_at AS CreatedAt, status AS Status, updated_at AS UpdatedAt, name_length AS NameLength FROM template WHERE id <= @max ORDER BY id", new { max = 100 })).AsList();
    }

    /// <summary>
    /// Reads one hundred rows with EF Core, without tracking
    /// </summary>
    [Benchmark, BenchmarkCategory("Hundred")]
    public async Task<List<Row>> Hundred_EfCoreAsync()
    {
        await using BenchContext context = new(CreateOptions());
        return await context.Rows.AsNoTracking().Where(r => r.Id <= 100).OrderBy(r => r.Id).ToListAsync();
    }

    /// <summary>
    /// Reads one hundred rows with ADO.NET
    /// </summary>
    [Benchmark, BenchmarkCategory("Hundred")]
    public async Task<List<Row>> Hundred_AdoAsync() => await ReadManyAsync(100);

    /// <summary>
    /// Reads ten thousand rows with Zenze
    /// </summary>
    [Benchmark(Baseline = true), BenchmarkCategory("TenThousand")]
    public async Task<List<FixtureEntity>> TenThousand_ZenzeAsync()
    {
        await using QuerySession session = new(DataSource, PostgreSqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        return await crudder.SelectAllAsync(orderBy: [(crudder.Table.Id, SortDirection.Ascending)]);
    }

    /// <summary>
    /// Reads ten thousand rows with Dapper
    /// </summary>
    [Benchmark, BenchmarkCategory("TenThousand")]
    public async Task<List<Row>> TenThousand_DapperAsync()
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<Row>("SELECT id AS Id, name AS Name, notes AS Notes, created_at AS CreatedAt, status AS Status, updated_at AS UpdatedAt, name_length AS NameLength FROM template ORDER BY id")).AsList();
    }

    /// <summary>
    /// Reads ten thousand rows with EF Core, without tracking
    /// </summary>
    [Benchmark, BenchmarkCategory("TenThousand")]
    public async Task<List<Row>> TenThousand_EfCoreAsync()
    {
        await using BenchContext context = new(CreateOptions());
        return await context.Rows.AsNoTracking().OrderBy(r => r.Id).ToListAsync();
    }

    /// <summary>
    /// Reads ten thousand rows with ADO.NET
    /// </summary>
    [Benchmark, BenchmarkCategory("TenThousand")]
    public async Task<List<Row>> TenThousand_AdoAsync() => await ReadManyAsync(10000);

    /// <summary>
    /// Inserts one row with Zenze, reading back the generated key and the defaults
    /// </summary>
    [Benchmark(Baseline = true), BenchmarkCategory("Insert")]
    public async Task<int> Insert_ZenzeAsync()
    {
        await using QuerySession session = new(DataSource, PostgreSqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        return await crudder.InsertAsync(new FixtureEntity { Name = "n" + _counter++, Notes = "x", CreatedAt = new DateTime(2026, 1, 1) });
    }

    /// <summary>
    /// Inserts one row with Dapper, reading back the key
    /// </summary>
    [Benchmark, BenchmarkCategory("Insert")]
    public async Task<int> Insert_DapperAsync()
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>("INSERT INTO template (name, notes, created_at) VALUES (@name, @notes, @created) RETURNING id", new { name = "n" + _counter++, notes = "x", created = new DateTime(2026, 1, 1) });
    }

    /// <summary>
    /// Inserts one row with EF Core, reading back the generated key, the defaults and the computed column
    /// </summary>
    [Benchmark, BenchmarkCategory("Insert")]
    public async Task<int> Insert_EfCoreAsync()
    {
        await using BenchContext context = new(CreateOptions());
        Row slim = new() { Name = "n" + _counter++, Notes = "x", CreatedAt = new DateTime(2026, 1, 1) };
        context.Rows.Add(slim);
        await context.SaveChangesAsync();
        return slim.Id;
    }

    /// <summary>
    /// Inserts one row with ADO.NET, reading back the key
    /// </summary>
    [Benchmark, BenchmarkCategory("Insert")]
    public async Task<int> Insert_AdoAsync()
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        await using NpgsqlCommand command = new("INSERT INTO template (name, notes, created_at) VALUES ($1, $2, $3) RETURNING id", connection);
        command.Parameters.AddWithValue("n" + _counter++);
        command.Parameters.AddWithValue("x");
        command.Parameters.AddWithValue(new DateTime(2026, 1, 1));
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    /// <summary>
    /// Reads a row, changes the notes and saves it with Zenze, which writes only the changed column
    /// </summary>
    [Benchmark(Baseline = true), BenchmarkCategory("Update")]
    public async Task<int> Update_ZenzeAsync()
    {
        await using QuerySession session = new(DataSource, PostgreSqlDialect.Instance);
        FixtureCrudder crudder = new CrudderFactory(session).Create<FixtureCrudder>();
        FixtureEntity? entity = await crudder.SelectByPrimaryKeyAsync(7000);
        if (entity == null) throw new InvalidOperationException("The row 7000 does not exist");
        entity.Notes = "u" + _counter++;
        return await crudder.UpdateAsync(entity);
    }

    /// <summary>
    /// Reads a row, changes the notes and saves it with Dapper
    /// </summary>
    [Benchmark, BenchmarkCategory("Update")]
    public async Task<int> Update_DapperAsync()
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        Row row = await connection.QuerySingleAsync<Row>("SELECT id AS Id, name AS Name, notes AS Notes, created_at AS CreatedAt, status AS Status, updated_at AS UpdatedAt, name_length AS NameLength FROM template WHERE id = @id", new { id = 7000 });
        return await connection.ExecuteAsync("UPDATE template SET notes = @notes WHERE id = @id", new { notes = "u" + _counter++, id = row.Id });
    }

    /// <summary>
    /// Reads a row, changes the notes and saves it with EF Core, which tracks the change
    /// </summary>
    [Benchmark, BenchmarkCategory("Update")]
    public async Task<int> Update_EfCoreAsync()
    {
        await using BenchContext context = new(CreateOptions());
        Row row = await context.Rows.SingleAsync(r => r.Id == 7000);
        row.Notes = "u" + _counter++;
        return await context.SaveChangesAsync();
    }

    /// <summary>
    /// Reads a row, changes the notes and saves it with ADO.NET
    /// </summary>
    [Benchmark, BenchmarkCategory("Update")]
    public async Task<int> Update_AdoAsync()
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        await using (NpgsqlCommand read = new($"SELECT {COLUMNS} FROM template WHERE id = $1", connection))
        {
            read.Parameters.AddWithValue(7000);
            await using NpgsqlDataReader reader = await read.ExecuteReaderAsync();
            await reader.ReadAsync();
            ReadRow(reader);
        }
        await using NpgsqlCommand command = new("UPDATE template SET notes = $1 WHERE id = $2", connection);
        command.Parameters.AddWithValue("u" + _counter++);
        command.Parameters.AddWithValue(7000);
        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Reads one row by key with EF Core tuned: pooled context and compiled query
    /// </summary>
    [Benchmark, BenchmarkCategory("OneRow")]
    public async Task<Row?> OneRow_EfCoreTunedAsync()
    {
        await using BenchContext context = Pool.CreateDbContext();
        return await TunedEf.OneRowAsync(context, 5000);
    }

    /// <summary>
    /// Reads one hundred rows with EF Core tuned: pooled context and compiled query
    /// </summary>
    [Benchmark, BenchmarkCategory("Hundred")]
    public async Task<List<Row>> Hundred_EfCoreTunedAsync()
    {
        await using BenchContext context = Pool.CreateDbContext();
        return await TunedEf.UpToAsync(context, 100);
    }

    /// <summary>
    /// Reads ten thousand rows with EF Core tuned: pooled context and compiled query
    /// </summary>
    [Benchmark, BenchmarkCategory("TenThousand")]
    public async Task<List<Row>> TenThousand_EfCoreTunedAsync()
    {
        await using BenchContext context = Pool.CreateDbContext();
        return await TunedEf.AllAsync(context);
    }

    /// <summary>
    /// Inserts one row with EF Core tuned: pooled context
    /// </summary>
    [Benchmark, BenchmarkCategory("Insert")]
    public async Task<int> Insert_EfCoreTunedAsync()
    {
        await using BenchContext context = Pool.CreateDbContext();
        return await TunedEf.InsertAsync(context, "n" + _counter++);
    }

    /// <summary>
    /// Reads a row, changes the notes and saves it with EF Core tuned: pooled context and compiled query
    /// </summary>
    [Benchmark, BenchmarkCategory("Update")]
    public async Task<int> Update_EfCoreTunedAsync()
    {
        await using BenchContext context = Pool.CreateDbContext();
        return await TunedEf.UpdateAsync(context, 7000, "u" + _counter++);
    }

    /// <summary>
    /// Creates the options of a context on the database
    /// </summary>
    /// <returns>The options</returns>
    private DbContextOptions<BenchContext> CreateOptions() => new DbContextOptionsBuilder<BenchContext>().UseNpgsql(DataSource).Options;

    /// <summary>
    /// Reads the rows up to a key with ADO.NET
    /// </summary>
    /// <param name="max">The last key to read</param>
    /// <returns>The rows, in key order</returns>
    private async Task<List<Row>> ReadManyAsync(int max)
    {
        await using NpgsqlConnection connection = await DataSource.OpenConnectionAsync();
        await using NpgsqlCommand command = new($"SELECT {COLUMNS} FROM template WHERE id <= $1 ORDER BY id", connection);
        command.Parameters.AddWithValue(max);
        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync();
        List<Row> rows = [];
        while (await reader.ReadAsync())
        {
            rows.Add(ReadRow(reader));
        }
        return rows;
    }

    /// <summary>
    /// Reads the current row of a reader into a row object
    /// </summary>
    /// <param name="reader">The reader, positioned on a row</param>
    /// <returns>The row</returns>
    private static Row ReadRow(NpgsqlDataReader reader) => new() { Id = reader.GetInt32(0), Name = reader.GetString(1), Notes = reader.IsDBNull(2) ? null : reader.GetString(2), CreatedAt = reader.GetDateTime(3), Status = Enum.Parse<FixtureEnums.Status>(reader.GetString(4), true), UpdatedAt = reader.GetDateTime(5), NameLength = reader.GetInt32(6) };
}
