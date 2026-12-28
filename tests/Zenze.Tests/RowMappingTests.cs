using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Zenze.Ado;
using Zenze.Providers.MySql;
using Zenze.Queries.Sessions;
using Zenze.Queries.Statements;
using Zenze.Tests.Support;

namespace Zenze.Tests;

/// <summary>
/// Protects the mapping of the rows of a result onto objects: the columns are matched with the members by name, case and underscores ignored, or by the attribute,
/// the values are converted to the type of the member, the shapes of result are kept and told apart, and a type that cannot be mapped is refused with a clear message.
/// </summary>
public sealed class RowMappingTests
{
    /// <summary>
    /// Creates a data table with the given columns and rows, a null value being NULL.
    /// </summary>
    private static DataTable CreateTable((string Name, Type Type)[] columns, params object?[][] rows)
    {
        DataTable table = new();
        foreach ((string name, Type type) in columns)
        {
            table.Columns.Add(name, type);
        }
        foreach (object?[] row in rows)
        {
            table.Rows.Add([.. row.Select(value => value ?? DBNull.Value)]);
        }
        return table;
    }

    /// <summary>
    /// Maps the rows of a table onto objects of a type through a session that gives the table.
    /// </summary>
    private static Task<List<TRow>> ReadAsync<TRow>(DataTable table) => new TableDbSession(table).GetRowsAsync<TRow>("SELECT 1");

    /// <summary>
    /// Represents a user with the members that the columns of the tests read.
    /// </summary>
    public sealed class UserRow
    {
        /// <summary>
        /// Gets or sets the identifier
        /// </summary>
        public int Id { get; set; }

        /// <summary>
        /// Gets or sets the name
        /// </summary>
        public string UserName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the creation time
        /// </summary>
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>
    /// Represents a row with a member that reads a column with another name, and one that has no column.
    /// </summary>
    public sealed class NamedRow
    {
        /// <summary>
        /// Gets or sets the nickname, read from the column nick
        /// </summary>
        [ZenzeColumnName("nick")]
        public string Alias { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value that no column gives
        /// </summary>
        public int Missing { get; set; } = 7;
    }

    /// <summary>
    /// Represents a row with a member of each kind that is converted from another type.
    /// </summary>
    public sealed class ConvertedRow
    {
        /// <summary>
        /// Gets or sets a number read from a bigger one
        /// </summary>
        public int Small { get; set; }

        /// <summary>
        /// Gets or sets a number read from a smaller one
        /// </summary>
        public long Big { get; set; }

        /// <summary>
        /// Gets or sets an enumeration read from its name
        /// </summary>
        public DayOfWeek FromName { get; set; }

        /// <summary>
        /// Gets or sets an enumeration read from its number
        /// </summary>
        public DayOfWeek FromNumber { get; set; }

        /// <summary>
        /// Gets or sets a decimal read from a floating point number
        /// </summary>
        public decimal Money { get; set; }

        /// <summary>
        /// Gets or sets a date read from a date and time
        /// </summary>
        public DateOnly Day { get; set; }

        /// <summary>
        /// Gets or sets a time read from a time span
        /// </summary>
        public TimeOnly Clock { get; set; }

        /// <summary>
        /// Gets or sets a date and time with offset read from a date and time
        /// </summary>
        public DateTimeOffset Moment { get; set; }

        /// <summary>
        /// Gets or sets a GUID read from text
        /// </summary>
        public Guid Code { get; set; }

        /// <summary>
        /// Gets or sets a boolean read from a number
        /// </summary>
        public bool Flag { get; set; }

        /// <summary>
        /// Gets or sets text read from a number
        /// </summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a nullable number read from a bigger one
        /// </summary>
        public int? Optional { get; set; }
    }

    /// <summary>
    /// Represents a record read through its constructor, with a column named by the attribute and an optional parameter, and a property set after it.
    /// </summary>
    /// <param name="Id">The identifier</param>
    /// <param name="Name">The name, read from the column user_name</param>
    /// <param name="Notes">The notes, null when no column gives them</param>
    public sealed record UserRecord(int Id, [ZenzeColumnName("user_name")] string Name, string? Notes = null)
    {
        /// <summary>
        /// Gets or sets a value read by property, since it is not a parameter of the constructor
        /// </summary>
        public int Extra { get; set; }
    }

    /// <summary>
    /// Represents a type that cannot be built, since its only constructor is not public.
    /// </summary>
    public sealed class HiddenConstructorRow
    {
        /// <summary>
        /// Creates the row, which no reader can call
        /// </summary>
        private HiddenConstructorRow()
        {
        }

        /// <summary>
        /// Gets or sets the identifier
        /// </summary>
        public int Id { get; set; }
    }

    /// <summary>
    /// Represents a type with two members that read the same column.
    /// </summary>
    public sealed class AmbiguousRow
    {
        /// <summary>
        /// Gets or sets the first member
        /// </summary>
        public int FooBar { get; set; }

        /// <summary>
        /// Gets or sets the second member
        /// </summary>
        public int Foo_Bar { get; set; }
    }

    /// <summary>
    /// Represents a row with only the identifier, for the tests of the shapes of result.
    /// </summary>
    public sealed class IdRow
    {
        /// <summary>
        /// Gets or sets the identifier
        /// </summary>
        public int Id { get; set; }
    }

    /// <summary>
    /// Represents a record with optional parameters of several types, whose declared values are the ones kept when no column gives them.
    /// </summary>
    /// <param name="Id">The identifier</param>
    /// <param name="Status">The status, active unless a column gives it</param>
    /// <param name="Retries">The retries, 3 unless a column gives them</param>
    /// <param name="Day">The day, Friday unless a column gives it</param>
    /// <param name="Limit">The limit, 5 unless a column gives it</param>
    public sealed record DefaultedRecord(int Id, string Status = "active", int Retries = 3, DayOfWeek Day = DayOfWeek.Friday, int? Limit = 5);

    /// <summary>
    /// Represents a record with a single member, named for its column by the attribute on the parameter only.
    /// </summary>
    /// <param name="Name">The name, read from the column user_name</param>
    public sealed record NamedRecord([ZenzeColumnName("user_name")] string Name);

    /// <summary>
    /// Represents a record with a single member, for the tests of the columns with the same name.
    /// </summary>
    /// <param name="Id">The identifier</param>
    public sealed record IdRecord(int Id);

    /// <summary>
    /// Represents a type with two public constructors with the same number of parameters, so that none is the one to use.
    /// </summary>
    public sealed class TwoConstructorsRow
    {
        /// <summary>
        /// Creates the row from an identifier
        /// </summary>
        /// <param name="id">The identifier</param>
        public TwoConstructorsRow(int id)
        {
            Id = id;
        }

        /// <summary>
        /// Creates the row from a name
        /// </summary>
        /// <param name="name">The name</param>
        public TwoConstructorsRow(string name)
        {
            Id = name.Length;
        }

        /// <summary>
        /// Gets the identifier
        /// </summary>
        public int Id { get; }
    }

    /// <summary>
    /// Represents an abstract type, that cannot be built.
    /// </summary>
    public abstract class AbstractRow
    {
        /// <summary>
        /// Gets or sets the identifier
        /// </summary>
        public int Id { get; set; }
    }

    /// <summary>
    /// Represents a row with a number that is a small integer, to see a value that does not fit.
    /// </summary>
    public sealed class SmallRow
    {
        /// <summary>
        /// Gets or sets the number
        /// </summary>
        public int Number { get; set; }
    }

    /// <summary>
    /// Represents a record whose property, and not its parameter, carries the attribute that names the column.
    /// </summary>
    /// <param name="Id">The identifier</param>
    /// <param name="Name">The name, read from the column user_name through the attribute of the property</param>
    public sealed record PropertyAttributeRecord(int Id, [property: ZenzeColumnName("user_name")] string Name);

    /// <summary>
    /// Represents a class whose constructor takes a name and whose property of the same name is read from another column, named by an attribute.
    /// </summary>
    public sealed class MixedRow
    {
        /// <summary>
        /// Creates the row from a name, that the property then replaces when the column of its attribute is in the result
        /// </summary>
        /// <param name="name">The name</param>
        public MixedRow(string name)
        {
            Name = name;
        }

        /// <summary>
        /// Gets or sets the name, read from the column nick
        /// </summary>
        [ZenzeColumnName("nick")]
        public string Name { get; set; }
    }

    /// <summary>
    /// Represents a class with two constructors of different length, of which the longest is the one to use.
    /// </summary>
    public sealed class TwoLengthsRow
    {
        /// <summary>
        /// Creates the row from its identifier
        /// </summary>
        /// <param name="id">The identifier</param>
        public TwoLengthsRow(int id)
        {
            Id = id;
        }

        /// <summary>
        /// Creates the row from its identifier and its name
        /// </summary>
        /// <param name="id">The identifier</param>
        /// <param name="name">The name</param>
        public TwoLengthsRow(int id, string name)
        {
            Id = id;
            Name = name;
        }

        /// <summary>
        /// Gets the identifier
        /// </summary>
        public int Id { get; }

        /// <summary>
        /// Gets the name
        /// </summary>
        public string Name { get; } = "none";
    }

    /// <summary>
    /// Checks that the columns are read by the members with their names, ignoring case and underscores, and the columns without a member are ignored.
    /// </summary>
    [Fact]
    public async Task ColumnsAreMatchedByNameIgnoringCaseAndUnderscores()
    {
        DataTable table = CreateTable([("id", typeof(int)), ("user_name", typeof(string)), ("CREATED_AT", typeof(DateTime)), ("unknown", typeof(string))],
            [1, "anna", new DateTime(2026, 1, 2), "x"],
            [2, "bruno", new DateTime(2026, 3, 4), "y"]);
        List<UserRow> rows = await ReadAsync<UserRow>(table);
        Assert.Equal(2, rows.Count);
        Assert.Equal((1, "anna", new DateTime(2026, 1, 2)), (rows[0].Id, rows[0].UserName, rows[0].CreatedAt));
        Assert.Equal((2, "bruno", new DateTime(2026, 3, 4)), (rows[1].Id, rows[1].UserName, rows[1].CreatedAt));
    }

    /// <summary>
    /// Checks that a member with the attribute reads the column of the attribute and not the one with its own name, and a member without a column keeps its value.
    /// </summary>
    [Fact]
    public async Task AttributeNamesTheColumn()
    {
        DataTable table = CreateTable([("alias", typeof(string)), ("nick", typeof(string))], ["from the member", "from the attribute"]);
        NamedRow row = Assert.Single(await ReadAsync<NamedRow>(table));
        Assert.Equal("from the attribute", row.Alias);
        Assert.Equal(7, row.Missing);
    }

    /// <summary>
    /// Checks that a NULL gives the default of the type, also for a number that is not nullable.
    /// </summary>
    [Fact]
    public async Task NullsBecomeDefaults()
    {
        DataTable table = CreateTable([("id", typeof(int)), ("user_name", typeof(string)), ("created_at", typeof(DateTime))], new object?[] { null, null, null });
        UserRow row = Assert.Single(await ReadAsync<UserRow>(table));
        Assert.Equal((0, null, default(DateTime)), (row.Id, row.UserName, row.CreatedAt));
    }

    /// <summary>
    /// Checks that the values are converted to the type of the member when the driver gives another one: numbers, enumerations, decimals, dates, times, GUIDs, booleans and text.
    /// </summary>
    [Fact]
    public async Task ValuesAreConvertedToTheTypeOfTheMember()
    {
        Guid code = Guid.NewGuid();
        DataTable table = CreateTable([("small", typeof(long)), ("big", typeof(int)), ("from_name", typeof(string)), ("from_number", typeof(int)), ("money", typeof(double)), ("day", typeof(DateTime)),
            ("clock", typeof(TimeSpan)), ("moment", typeof(DateTime)), ("code", typeof(string)), ("flag", typeof(int)), ("text", typeof(int)), ("optional", typeof(long))],
            [5L, 6, "Friday", 2, 1.5d, new DateTime(2026, 5, 6, 7, 8, 9), new TimeSpan(10, 11, 12), new DateTime(2026, 1, 2, 3, 4, 5), code.ToString(), 1, 42, 9L],
            [5L, 6, "friday", 2, 1.5d, new DateTime(2026, 5, 6), new TimeSpan(1, 2, 3), new DateTime(2026, 1, 2), code.ToString(), 0, 7, null]);
        List<ConvertedRow> rows = await ReadAsync<ConvertedRow>(table);
        ConvertedRow first = rows[0];
        Assert.Equal((5, 6L, DayOfWeek.Friday, DayOfWeek.Tuesday, 1.5m), (first.Small, first.Big, first.FromName, first.FromNumber, first.Money));
        Assert.Equal((new DateOnly(2026, 5, 6), new TimeOnly(10, 11, 12), code, true, "42", (int?)9), (first.Day, first.Clock, first.Code, first.Flag, first.Text, first.Optional));
        Assert.Equal(new DateTimeOffset(new DateTime(2026, 1, 2, 3, 4, 5)), first.Moment);
        Assert.Equal((DayOfWeek.Friday, false, "7", (int?)null), (rows[1].FromName, rows[1].Flag, rows[1].Text, rows[1].Optional));
    }

    /// <summary>
    /// Checks that a record is built with its constructor, the parameter without a column gets its default, and a property that is not a parameter is set after it.
    /// </summary>
    [Fact]
    public async Task RecordsAreBuiltWithTheirConstructor()
    {
        DataTable table = CreateTable([("id", typeof(int)), ("user_name", typeof(string)), ("extra", typeof(int))], [3, "carla", 11]);
        UserRecord row = Assert.Single(await ReadAsync<UserRecord>(table));
        Assert.Equal((3, "carla", (string?)null, 11), (row.Id, row.Name, row.Notes, row.Extra));
    }

    /// <summary>
    /// Checks that a simple type is read from the first column, and a NULL gives the default.
    /// </summary>
    [Fact]
    public async Task SimpleTypesReadTheFirstColumn()
    {
        DataTable table = CreateTable([("n", typeof(long)), ("ignored", typeof(string))], [4L, "a"], [null, "b"]);
        Assert.Equal(new[] { 4, 0 }, await ReadAsync<int>(table));
        Assert.Equal(new long?[] { 4, null }, await ReadAsync<long?>(table));
        Assert.Equal(new[] { "4", null }, await ReadAsync<string?>(table));
        Assert.Equal(new[] { DayOfWeek.Thursday, DayOfWeek.Sunday }, await ReadAsync<DayOfWeek>(CreateTable([("d", typeof(int))], [4], [null])));
    }

    /// <summary>
    /// Checks that a type without a public constructor, a type with two members for one column and a result with no column for the type are refused with the reason.
    /// </summary>
    [Fact]
    public async Task TypesThatCannotBeMappedAreRefused()
    {
        InvalidOperationException hidden = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync<HiddenConstructorRow>(CreateTable([("id", typeof(int))], [1])));
        Assert.Contains("no public constructor", hidden.Message);
        InvalidOperationException ambiguous = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync<AmbiguousRow>(CreateTable([("foo_bar", typeof(int))], [1])));
        Assert.Contains("foobar", ambiguous.Message);
        InvalidOperationException none = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync<UserRow>(CreateTable([("x", typeof(int)), ("y", typeof(int))], [1, 2])));
        Assert.Contains("(x, y)", none.Message);
        Assert.Empty(await ReadAsync<UserRow>(CreateTable([("id", typeof(int))])));
    }

    /// <summary>
    /// Checks that a parameter of the constructor that no column gives keeps its declared value, of any type, and not the default of the type.
    /// </summary>
    [Fact]
    public async Task OptionalParametersKeepTheirDeclaredValue()
    {
        DefaultedRecord row = Assert.Single(await ReadAsync<DefaultedRecord>(CreateTable([("id", typeof(int))], [1])));
        Assert.Equal(new DefaultedRecord(1, "active", 3, DayOfWeek.Friday, 5), row);
        DefaultedRecord given = Assert.Single(await ReadAsync<DefaultedRecord>(CreateTable([("id", typeof(int)), ("retries", typeof(int)), ("limit", typeof(int))], [2, 9, null])));
        Assert.Equal(new DefaultedRecord(2, "active", 9, DayOfWeek.Friday, null), given);
    }

    /// <summary>
    /// Checks that when two columns have the same name the first one is read, for a class and for a record, and the second never replaces it.
    /// </summary>
    [Fact]
    public async Task FirstColumnWinsWhenTwoHaveTheSameName()
    {
        DataTable table = CreateTable([("id", typeof(int)), ("i_d", typeof(int))], [1, 2]);
        Assert.Equal(1, Assert.Single(await ReadAsync<IdRow>(table)).Id);
        Assert.Equal(1, Assert.Single(await ReadAsync<IdRecord>(table)).Id);
    }

    /// <summary>
    /// Checks that the attribute on the parameter of a record names the column, and a column with the name of the property does not replace the value read by the constructor.
    /// </summary>
    [Fact]
    public async Task AttributeOnTheConstructorParameterNamesTheColumn()
    {
        NamedRecord row = Assert.Single(await ReadAsync<NamedRecord>(CreateTable([("name", typeof(string)), ("user_name", typeof(string))], ["wrong", "right"])));
        Assert.Equal("right", row.Name);
        Assert.Equal("wrong", Assert.Single(await ReadAsync<NamedRecord>(CreateTable([("user_name", typeof(string)), ("name", typeof(string))], ["wrong", "right"]))).Name);
    }

    /// <summary>
    /// Checks that an integer that does not fit the member throws an overflow, and one that fits is read.
    /// </summary>
    [Fact]
    public async Task IntegersThatDoNotFitThrowAnOverflow()
    {
        Assert.Equal(7, Assert.Single(await ReadAsync<SmallRow>(CreateTable([("number", typeof(long))], [7L]))).Number);
        await Assert.ThrowsAsync<OverflowException>(() => ReadAsync<SmallRow>(CreateTable([("number", typeof(long))], [3_000_000_000L])));
    }

    /// <summary>
    /// Checks that two constructors with the same number of parameters, and an abstract type, are refused with the reason, and the conflict of two members names them.
    /// </summary>
    [Fact]
    public async Task AmbiguousAndAbstractTypesAreRefused()
    {
        InvalidOperationException twoConstructors = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync<TwoConstructorsRow>(CreateTable([("id", typeof(int))], [1])));
        Assert.Contains("more than one public constructor", twoConstructors.Message);
        InvalidOperationException abstractType = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync<AbstractRow>(CreateTable([("id", typeof(int))], [1])));
        Assert.Contains("abstract", abstractType.Message);
        InvalidOperationException conflict = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadAsync<AmbiguousRow>(CreateTable([("foo_bar", typeof(int))], [1])));
        Assert.Contains("FooBar and Foo_Bar", conflict.Message);
    }

    /// <summary>
    /// Checks that the attribute on the property of a record, or of a class whose constructor takes other parameters, names the column too.
    /// </summary>
    [Fact]
    public async Task AttributeOnThePropertyNamesTheColumn()
    {
        PropertyAttributeRecord record = Assert.Single(await ReadAsync<PropertyAttributeRecord>(CreateTable([("id", typeof(int)), ("user_name", typeof(string))], [1, "dora"])));
        Assert.Equal(new PropertyAttributeRecord(1, "dora"), record);
        MixedRow mixed = Assert.Single(await ReadAsync<MixedRow>(CreateTable([("nick", typeof(string))], ["ed"])));
        Assert.Equal("ed", mixed.Name);
    }

    /// <summary>
    /// Checks that of two constructors of different length the longest is used, with the parameters that no column gives set to their default.
    /// </summary>
    [Fact]
    public async Task LongestConstructorIsUsed()
    {
        TwoLengthsRow row = Assert.Single(await ReadAsync<TwoLengthsRow>(CreateTable([("id", typeof(int))], [4])));
        Assert.Equal((4, (string?)null), (row.Id, row.Name));
    }

    /// <summary>
    /// Checks that results with the same columns reuse the mapper, results with other columns, or the same names with other types, get their own, and when many shapes pass the old ones are replaced and still work.
    /// </summary>
    [Fact]
    public async Task ShapesOfResultAreKeptAndToldApart()
    {
        DataTable first = CreateTable([("id", typeof(int)), ("a", typeof(string))], [1, "x"]);
        DataTable reversed = CreateTable([("a", typeof(string)), ("id", typeof(int))], ["x", 2]);
        DataTable retyped = CreateTable([("id", typeof(long)), ("a", typeof(string))], [3L, "x"]);
        Assert.Equal(1, Assert.Single(await ReadAsync<IdRow>(first)).Id);
        Assert.Equal(2, Assert.Single(await ReadAsync<IdRow>(reversed)).Id);
        Assert.Equal(3, Assert.Single(await ReadAsync<IdRow>(retyped)).Id);
        for (int i = 0; i < 100; i++)
        {
            DataTable other = CreateTable([($"extra{i}", typeof(string)), ("id", typeof(int))], ["x", i]);
            Assert.Equal(i, Assert.Single(await ReadAsync<IdRow>(other)).Id);
        }
        Assert.Equal(1, Assert.Single(await ReadAsync<IdRow>(first)).Id);
        Assert.Equal(2, Assert.Single(await ReadAsync<IdRow>(reversed)).Id);
    }

    /// <summary>
    /// Checks that results read at the same time on many threads, with a few shapes, are all mapped correctly.
    /// </summary>
    [Fact]
    public async Task ManyThreadsMapTheSameTypeTogether()
    {
        await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(async () =>
        {
            DataTable table = i % 2 == 0
                ? CreateTable([("Id", typeof(int)), ("user_name", typeof(string))], [i, "n"])
                : CreateTable([("user_name", typeof(string)), ("Id", typeof(int))], ["n", i]);
            UserRow row = Assert.Single(await ReadAsync<UserRow>(table));
            Assert.Equal((i, "n"), (row.Id, row.UserName));
        })));
    }

    /// <summary>
    /// Checks that the query session reads text and queries of the query builder onto objects, building the query with its dialect before running it.
    /// </summary>
    [Fact]
    public async Task QuerySessionReadsTextAndQueriesOntoObjects()
    {
        TableDbSession inner = new(CreateTable([("id", typeof(int)), ("user_name", typeof(string))], [1, "anna"]));
        await using QuerySession session = new(inner, MySqlDialect.Instance);
        UserRow fromQuery = Assert.Single(await session.GetRowsAsync<UserRow>(new SelectQuery().Select("id", "user_name").From("users")));
        UserRow fromText = Assert.Single(await session.GetRowsAsync<UserRow>("SELECT id, user_name FROM users"));
        Assert.Equal(("anna", "anna"), (fromQuery.UserName, fromText.UserName));
        Assert.Equal(["SELECT `id`, `user_name` FROM `users`", "SELECT id, user_name FROM users"], inner.Sql);
    }
}
