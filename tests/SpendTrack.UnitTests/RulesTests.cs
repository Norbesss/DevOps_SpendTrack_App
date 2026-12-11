using SpendTrack.Application;
using SpendTrack.Domain;

namespace SpendTrack.UnitTests;

public class RulesTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1.001, false)]
    [InlineData(1.01, true)]
    [InlineData(1000000000000, false)]
    public void Money_rule(decimal value, bool expected) => Assert.Equal(expected, Rules.ValidMoney(value));

    [Fact]
    public void Month_uses_exclusive_upper_boundary()
    {
        var (start, end) = Rules.Month("2026-12");
        Assert.Equal(new DateOnly(2026, 12, 1), start);
        Assert.Equal(new DateOnly(2027, 1, 1), end);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("garbage")]
    public void Month_rejects_bad_input(string value) => Assert.Throws<ArgumentException>(() => Rules.Month(value));

    [Fact]
    public void Csv_handles_quoted_comma_and_newline()
    {
        var text = "external_id,date,type,amount,category,description\nA,2026-12-01,Expense,15.25,Food,\"Lunch, with tea\"\nB,2026-12-02,Income,100,Salary,\"two\nlines\"";
        var (rows, errors) = CsvParser.Parse(text);
        Assert.Empty(errors);
        Assert.Equal(2, rows.Count);
        Assert.Equal("Lunch, with tea", rows[0].Description);
        Assert.Equal("two\nlines", rows[1].Description);
    }

    [Fact]
    public void Csv_rejects_wrong_header()
    {
        var (_, errors) = CsvParser.Parse("id,date\n1,2026-12-01");
        Assert.Equal("invalid_header", Assert.Single(errors).Code);
    }

    [Theory]
    [InlineData("A,2026-12-01,Expense,0,Food,x", "amount")]
    [InlineData("A,2026-13-01,Expense,1,Food,x", "date")]
    [InlineData("A,2026-12-01,Other,1,Food,x", "type")]
    [InlineData(",2026-12-01,Expense,1,Food,x", "external_id")]
    [InlineData("A,2026-12-01,Expense,1,Food", "field_count")]
    public void Csv_reports_row_and_error(string row, string code)
    {
        var (_, errors) = CsvParser.Parse("external_id,date,type,amount,category,description\n" + row);
        var error = Assert.Single(errors);
        Assert.Equal(2, error.Line);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public void Duplicate_identity_compares_all_business_fields()
    {
        var category = new Category { Name = "Food" };
        var saved = new Transaction { Category = category, CategoryId = category.Id, Date = new(2026, 12, 1), Amount = 10, Type = TransactionType.Expense, Description = "Lunch" };
        var row = new CsvRow(2, "id", saved.Date, saved.Type, saved.Amount, "Food", "Lunch");
        Assert.True(Rules.Same(row, saved));
        Assert.False(Rules.Same(row with { Amount = 11 }, saved));
        Assert.False(Rules.Same(row with { Description = "Dinner" }, saved));
    }
}
