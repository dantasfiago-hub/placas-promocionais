using System.Text;
using ExcelDataReader;
using Placas.Application;

namespace Placas.Infrastructure;

public sealed record SpreadsheetSheet(string Name, IReadOnlyList<object?[]> Rows);

public sealed record SpreadsheetData(
    IReadOnlyList<SpreadsheetSheet> Sheets,
    int SelectedSheetIndex,
    int HeaderRowIndex,
    IReadOnlyList<string> Headers,
    IReadOnlyList<SpreadsheetLine> Lines,
    bool Truncated,
    IReadOnlyList<string> Warnings);

public sealed class SpreadsheetReader
{
    public const int MaximumRows = 20000;
    public const int MaximumLinesForBatch = 2000;

    public SpreadsheetData Read(
        string path,
        CancellationToken cancellationToken = default,
        int selectedSheetIndex = 0,
        int headerRowIndex = -1)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var stream = File.OpenRead(path);
        using var reader = CreateReader(path, stream);

        var sheets = new List<SpreadsheetSheet>();
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rows = new List<object?[]>();
            var fieldCount = reader.FieldCount;
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (rows.Count >= MaximumRows) break;
                var row = new object?[fieldCount];
                for (var i = 0; i < fieldCount; i++)
                {
                    var value = reader.GetValue(i);
                    row[i] = value;
                }
                rows.Add(row);
            }
            sheets.Add(new(reader.Name, rows));
        } while (reader.NextResult());

        if (sheets.Count == 0)
            throw new InvalidDataException("A planilha não contém abas.");
        selectedSheetIndex = Math.Clamp(selectedSheetIndex, 0, sheets.Count - 1);
        var sheet = sheets[selectedSheetIndex];
        if (sheet.Rows.Count == 0)
            throw new InvalidDataException("A aba selecionada está vazia.");

        if (headerRowIndex < 0)
            headerRowIndex = sheet.Rows
                .Select((row, index) => (row, index))
                .FirstOrZero(item => item.row.Any(value => !string.IsNullOrWhiteSpace(CellText(value))));

        var headerRow = headerRowIndex < sheet.Rows.Count
            ? sheet.Rows[headerRowIndex] : [];
        var columnCount = sheet.Rows.Count == 0 ? 0 : sheet.Rows.Max(row => row.Length);
        var headers = CreateHeaders(headerRow, columnCount);
        var warnings = new List<string>();
        var lines = new List<SpreadsheetLine>();
        for (var i = headerRowIndex + 1; i < sheet.Rows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (lines.Count >= MaximumLinesForBatch) break;
            var row = sheet.Rows[i];
            if (row.All(value => string.IsNullOrWhiteSpace(CellText(value)))) continue;
            lines.Add(new(i + 1, row));
        }

        var hasLargeSheet = sheet.Rows.Count > MaximumRows;
        var hasTooManyLines = lines.Count >= MaximumLinesForBatch;
        if (hasLargeSheet || hasTooManyLines)
            warnings.Add($"A leitura foi limitada a 20.000 linhas da aba; o lote aceita no máximo 2.000 placas.");

        return new(sheetSelected(sheets, selectedSheetIndex), selectedSheetIndex, headerRowIndex,
            headers, lines, hasLargeSheet, warnings);
    }

    private static IReadOnlyList<SpreadsheetSheet> sheetSelected(
        IReadOnlyList<SpreadsheetSheet> sheets, int index) => sheets;

    private static IExcelDataReader CreateReader(string path, Stream stream)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".csv")
            throw new NotSupportedException("CSV_WITH_TEXTREADER");
        return ExcelReaderFactory.CreateReader(stream);
    }

    public SpreadsheetData ReadCsv(
        string path,
        CancellationToken cancellationToken = default,
        int headerRowIndex = -1)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension != ".csv")
            throw new InvalidOperationException("O arquivo não é CSV.");

        var rows = new List<object?[]>();
        using var stream = File.OpenRead(path);
        using var text = new StreamReader(stream, Encoding.UTF8, true);
        while (!text.EndOfStream)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (rows.Count >= MaximumRows) break;
            var line = text.ReadLine();
            rows.Add(ParseCsvLine(line ?? ""));
        }
        var sheet = new SpreadsheetSheet(Path.GetFileName(path), rows);
        if (rows.Count == 0)
            throw new InvalidDataException("O arquivo CSV está vazio.");
        if (headerRowIndex < 0)
            headerRowIndex = rows.FindIndex(row => row.Any(value => !string.IsNullOrWhiteSpace(CellText(value))));
        if (headerRowIndex < 0) headerRowIndex = 0;
        var columnCount = rows.Max(row => row.Length);
        var headers = CreateHeaders(rows[headerRowIndex], columnCount);
        var warnings = new List<string>();
        var lines = new List<SpreadsheetLine>();
        for (var i = headerRowIndex + 1; i < rows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (lines.Count >= MaximumLinesForBatch) break;
            var row = rows[i];
            if (row.All(value => string.IsNullOrWhiteSpace(CellText(value)))) continue;
            lines.Add(new(i + 1, row));
        }
        if (rows.Count >= MaximumRows)
            warnings.Add("A leitura foi limitada a 20.000 linhas da aba; o lote aceita no máximo 2.000 placas.");
        return new([sheet], 0, headerRowIndex, headers, lines, rows.Count >= MaximumRows, warnings);
    }

    public static IReadOnlyList<object?[]> ReadCsvRowsForTest(string csv) =>
        csv.Split('\n').Select(ParseCsvLine).ToList();

    public static IReadOnlyList<string> HeadersFor(IReadOnlyList<object?[]> rows, int headerRowIndex)
    {
        var columnCount = rows.Count == 0 ? 0 : rows.Max(row => row.Length);
        var header = headerRowIndex >= 0 && headerRowIndex < rows.Count ? rows[headerRowIndex] : [];
        return CreateHeaders(header, columnCount);
    }

    public static IReadOnlyList<string> GenericHeadersFor(IReadOnlyList<object?[]> rows)
    {
        var columnCount = rows.Count == 0 ? 0 : rows.Max(row => row.Length);
        return CreateHeaders([], columnCount);
    }

    private static List<string> CreateHeaders(IReadOnlyList<object?> row, int columnCount)
    {
        var headers = new string[columnCount];
        var used = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < columnCount; i++)
        {
            var baseName = i < row.Count ? CellText(row[i]).Trim() : "";
            if (baseName.Length == 0) baseName = $"Coluna {i + 1}";
            var candidate = baseName;
            if (used.TryGetValue(candidate, out var count))
            {
                count++;
                candidate = $"{baseName} ({count})";
                while (used.ContainsKey(candidate)) candidate = $"{baseName} ({++count})";
            }
            used[candidate] = 1;
            headers[i] = candidate;
        }
        return headers.ToList();
    }

    private static object?[] ParseCsvLine(string line)
    {
        var result = new List<object?>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (c == ',' && !quoted) { result.Add(field.ToString().Trim()); field.Clear(); }
            else if (c == ';' && !quoted && result.Count == 0)
                result.Add(field.ToString().Trim());
            else field.Append(c);
        }
        result.Add(field.ToString().Trim());
        return result.ToArray();
    }

    private static string CellText(object? value) =>
        value switch
        {
            null => "",
            DateTime date => date.ToString("dd/MM/yyyy"),
            IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture) ?? "",
            _ => value.ToString()?.Trim() ?? ""
        };
}

internal static class EnumerableExtensions
{
    public static int FirstOrZero<T>(this IEnumerable<T> source, Func<T, bool> predicate)
    {
        var index = 0;
        foreach (var item in source) { if (predicate(item)) return index; index++; }
        return 0;
    }
}
