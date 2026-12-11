using System.Globalization;
using Microsoft.VisualBasic.FileIO;
using SpendTrack.Domain;

namespace SpendTrack.Application;

public record CsvRow(int Line, string ExternalId, DateOnly Date, TransactionType Type, decimal Amount, string Category, string Description);
public record CsvError(int Line, string Code);

public static class Rules
{
    public static bool ValidMoney(decimal value) => value > 0 && value <= 999999999999m && decimal.Round(value, 2) == value;
    public static bool ValidName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 100;
    public static bool ValidDescription(string? value) => value is not null && value.Length <= 500;
    public static bool Same(CsvRow row, Transaction item) => row.Date == item.Date && row.Type == item.Type && row.Amount == item.Amount && row.Category == item.Category.Name && row.Description == item.Description;
    public static (DateOnly Start, DateOnly End) Month(string month)
    {
        if (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) || month.Length != 7)
            throw new ArgumentException("month must be yyyy-MM");
        return (start, start.AddMonths(1));
    }
}

public static class CsvParser
{
    public static (List<CsvRow> Rows, List<CsvError> Errors) Parse(string text)
    {
        var rows = new List<CsvRow>();
        var errors = new List<CsvError>();
        using var reader = new StringReader(text.TrimStart('\uFEFF'));
        using var parser = new TextFieldParser(reader) { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        string[]? header;
        try { header = parser.ReadFields(); }
        catch (MalformedLineException) { return (rows, [new(1, "malformed_csv")]); }
        if (header is null || !header.SequenceEqual(["external_id", "date", "type", "amount", "category", "description"], StringComparer.Ordinal))
            return (rows, [new(1, "invalid_header")]);
        var line = 1;
        while (!parser.EndOfData)
        {
            line++;
            if (line > 1001) { errors.Add(new(line, "too_many_rows")); break; }
            string[]? fields;
            try { fields = parser.ReadFields(); }
            catch (MalformedLineException) { errors.Add(new(line, "malformed_csv")); continue; }
            if (fields is not { Length: 6 }) { errors.Add(new(line, "field_count")); continue; }
            var id = fields[0]; var dateText = fields[1]; var typeText = fields[2];
            var amountText = fields[3]; var category = fields[4]; var description = fields[5];
            if (string.IsNullOrWhiteSpace(id) || id.Length > 100) { errors.Add(new(line, "external_id")); continue; }
            if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) { errors.Add(new(line, "date")); continue; }
            if (!Enum.TryParse<TransactionType>(typeText, false, out var type) || !Enum.IsDefined(type)) { errors.Add(new(line, "type")); continue; }
            if (!decimal.TryParse(amountText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || !Rules.ValidMoney(amount)) { errors.Add(new(line, "amount")); continue; }
            if (!Rules.ValidName(category)) { errors.Add(new(line, "category")); continue; }
            if (!Rules.ValidDescription(description)) { errors.Add(new(line, "description")); continue; }
            rows.Add(new(line, id, date, type, amount, category, description));
        }
        return (rows, errors);
    }
}
