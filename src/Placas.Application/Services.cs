using System.Text.Json;
using System.Globalization;
using Placas.Domain;

namespace Placas.Application;

public interface ISpreadsheetImporter
{
    ImportBatch Read(
        string path,
        CancellationToken cancellationToken = default
    );
}

public sealed record ImportRecord(
    string Hash,
    string Name,
    string Created,
    int LinkedItems,
    bool Managed
);

public interface IStore
{
    bool Import(ImportBatch batch);
    void SaveItem(PriceItem item);
    void SaveFamily(FamilyInfo family);
    void SaveGroupDescription(string groupCode, string description);

    string? FindImage(string hash);
    string AddImage(string name, string hash, byte[] data, byte[] thumbnail);
    List<ImageInfo> Images();
    byte[]? GetImage(string id);
    void RenameImage(string id, string name);
    int DeleteImage(string id);
    void SetProductImage(string code, string? imageId);
    void SetFamilyImage(string familyCode, string? imageId);
    void DeleteItem(string id);
    int DeleteItems(IReadOnlyCollection<string> ids);

    List<ImportRecord> ListImports();

    int DeleteImport(string hash);

    int CountExpired(DateOnly date);

    int DeleteExpired(DateOnly date);

    List<PriceItem> Search(
        string text,
        SourceKind? source,
        int limit = 500
    );

    List<PriceItem> SearchPage(
        string text,
        SourceKind? source,
        int offset,
        int limit
    );

    List<string> SearchFamilies(string text, SourceKind? source);

    void ConfirmPromotion(string itemId, QuantityRule rule);

    List<PlateTemplate> Templates();

    void SaveTemplate(PlateTemplate template);

    void DeleteTemplate(string id);

    void SaveHistory(
        PrintBatch batch,
        string status,
        string detail
    );

    List<HistoryEntry> History();

    void Backup(string path);
}

public static class FamilyPlates
{
    public static string? Key(PriceItem item)
    {
        var hasFamily = !string.IsNullOrWhiteSpace(item.Family);
        if (hasFamily && !string.IsNullOrWhiteSpace(item.FamilyDescription)) return "F:" + FamilyCode.Key(item.Family!);
        if (item.Source == SourceKind.Promotion && !string.IsNullOrWhiteSpace(item.GroupCode)
            && !string.IsNullOrWhiteSpace(item.GroupDescription)) return "G:" + FamilyCode.Key(item.GroupCode!);
        return hasFamily ? "F:" + FamilyCode.Key(item.Family!) : null;
    }

    public static PriceItem Build(IReadOnlyList<PriceItem> items)
    {
        if (items.Count == 0) throw new InvalidOperationException("Nenhum produto informado.");
        var first = items[0];
        var key = Key(first) ?? throw new InvalidOperationException(
            $"O produto '{first.Description}' não tem família nem grupo de promoção com descrição.");
        if (items.Any(x => Key(x) != key))
            throw new InvalidOperationException("Os produtos informados pertencem a famílias ou grupos diferentes.");
        var isGroup = key.StartsWith("G:", StringComparison.Ordinal);
        var code = key[2..];
        var description = isGroup
            ? items.Select(x => x.GroupDescription).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
            : items.Select(x => x.FamilyDescription).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        if (description is null)
            throw new InvalidOperationException(
                $"A família {first.Family} não tem descrição. Edite um produto dela e preencha 'Descrição da família'.");
        var conditions = items.Select(x => (x.Source, x.Price, x.NormalPrice, x.Start, x.End, x.Quantity, x.Rule)).Distinct().Count();
        if (conditions > 1)
            throw new InvalidOperationException(
                $"Os produtos marcados de '{description}' têm preço, validade ou quantidade diferentes. " +
                "Marque apenas os que compartilham a mesma condição.");
        description = description.Trim();
        return first with
        {
            Id = $"{(isGroup ? "group" : "family")}:{code}:{first.Source}:{first.Start:yyyyMMdd}:{first.End:yyyyMMdd}",
            Code = (isGroup ? "grupo:" : "familia:") + code,
            DisplayCode = (isGroup ? "Grupo " : "Fam. ") + code,
            Description = description,
            SubDescription = null,
            FamilyDescription = isGroup ? first.FamilyDescription : description,
            GroupDescription = isGroup ? description : first.GroupDescription,
            ImageId = null, 
            FamilyImageId = isGroup ? null : items.Select(x => x.FamilyImageId).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
        };
    }
}

public static class GroupPlates
{
    public static PriceItem Build(IReadOnlyList<PriceItem> items)
    {
        if (items.Count == 0) throw new InvalidOperationException("Nenhum produto informado.");
        var first = items[0];
        if (first.Source != SourceKind.Promotion || string.IsNullOrWhiteSpace(first.GroupCode))
            throw new InvalidOperationException("O produto não pertence a um grupo de promoção.");

        var key = FamilyCode.Key(first.GroupCode);
        if (items.Any(x => x.Source != SourceKind.Promotion || string.IsNullOrWhiteSpace(x.GroupCode)
            || FamilyCode.Key(x.GroupCode) != key))
            throw new InvalidOperationException("Os produtos informados pertencem a grupos diferentes.");

        var description = items.Select(x => x.GroupDescription).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        if (description is null)
            throw new InvalidOperationException($"O grupo {first.GroupCode} não tem descrição.");

        var conditions = items.Select(x => (x.Price, x.NormalPrice, x.Start, x.End, x.Quantity, x.Rule)).Distinct().Count();
        if (conditions > 1)
            throw new InvalidOperationException(
                $"Os produtos marcados do grupo '{description}' têm preço, validade ou quantidade diferentes. " +
                "Marque apenas os que compartilham a mesma condição.");

        description = description.Trim();
        return first with
        {
            Id = $"group:{key}:{first.Source}:{first.Start:yyyyMMdd}:{first.End:yyyyMMdd}",
            Code = "grupo:" + key,
            DisplayCode = "Grupo " + key,
            Description = description,
            SubDescription = null,
            Family = null,
            FamilyDescription = description,
            GroupCode = key,
            GroupDescription = description,
            ImageId = null,
            FamilyImageId = null
        };
    }
}

public enum SpreadsheetFieldFormat { Text, Number, Currency, Date }

public sealed record SpreadsheetMapping(string Field, int? ColumnIndex, SpreadsheetFieldFormat Format, bool Required);
public sealed record SpreadsheetLine(int SourceRow, IReadOnlyList<object?> Cells);
public sealed record SpreadsheetIssue(int SourceRow, string Field, string Message);
public sealed record SpreadsheetPlateRow(int SourceRow, IReadOnlyDictionary<string, string> Values, int Copies, IReadOnlyList<SpreadsheetIssue> Issues);

public static class SpreadsheetMapper
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public static string NormalizeHeader(string value)
    {
        var normalized = value.Normalize(System.Text.NormalizationForm.FormD);
        var chars = normalized.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(char.ToLowerInvariant);
        return new string(chars.Where(char.IsLetterOrDigit).ToArray());
    }

    public static int? SuggestColumn(IReadOnlyList<string> headers, string field)
    {
        var key = NormalizeHeader(field);
        string[] aliases = field.ToLowerInvariant() switch
        {
            "codigo" => ["codigo", "codproduto", "produto"],
            "descricao" => ["descricao", "descricaoproduto", "produto"],
            "preco" => ["precooferta", "valorfinal", "precovenda", "preco"],
            "preco_normal" => ["preconormal", "valornormal", "precoregular"],
            "inicio" => ["datainicio", "inicio", "vigenciainicio"],
            "validade" => ["datatermino", "validade", "termino", "vigenciatermino"],
            "familia" => ["familia", "codigofamilia"],
            "descricao_familia" => ["descricaofamilia", "familia"],
            "quantidade" => ["quantidade", "qtd", "copia", "copias"],
            "condicao" => ["condicao", "quantidade"],
            _ => [field]
        };
        foreach (var alias in aliases)
        {
            var normalizedAlias = NormalizeHeader(alias);
            for (var i = 0; i < headers.Count; i++)
            {
                var candidate = NormalizeHeader(headers[i]);
                if (candidate == normalizedAlias)
                    return i;
            }
        }
        for (var i = 0; i < headers.Count; i++)
        {
            var candidate = NormalizeHeader(headers[i]);
            if (candidate == key || (!string.IsNullOrEmpty(candidate) && (candidate.Contains(key) || key.Contains(candidate))))
                return i;
        }
        return null;
    }

    public static List<SpreadsheetPlateRow> Resolve(IReadOnlyList<SpreadsheetLine> lines, IReadOnlyList<SpreadsheetMapping> mappings, int? copiesColumn, CancellationToken cancellationToken = default)
    {
        var result = new List<SpreadsheetPlateRow>();
        if (lines.Count > 2000) throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
        var totalCopies = 0;
        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var issues = new List<SpreadsheetIssue>();
            foreach (var mapping in mappings)
            {
                var raw = mapping.ColumnIndex is { } index && index < line.Cells.Count ? line.Cells[index] : null;
                var text = CellText(raw);
                if (mapping.Required && string.IsNullOrWhiteSpace(text))
                { issues.Add(new(line.SourceRow, mapping.Field, "Campo obrigatório vazio.")); continue; }
                if (string.IsNullOrWhiteSpace(text)) { values[mapping.Field] = ""; continue; }
                try
                {
                    values[mapping.Field] = mapping.Format switch
                    {
                        SpreadsheetFieldFormat.Text => text,
                        SpreadsheetFieldFormat.Number => ParseDecimal(text).ToString("0.########", Pt),
                        SpreadsheetFieldFormat.Currency => ParseDecimal(text).ToString("C2", Pt),
                        SpreadsheetFieldFormat.Date => ParseDate(text).ToString("dd/MM/yyyy", Pt),
                        _ => text
                    };
                }
                catch (Exception ex) when (ex is FormatException or OverflowException)
                {
                    issues.Add(new(line.SourceRow, mapping.Field, mapping.Format == SpreadsheetFieldFormat.Date ? "Data inválida; use dd/MM/yyyy." : "Valor numérico inválido."));
                    values[mapping.Field] = text;
                }
            }
            var copies = copiesColumn is { } copyIndex && copyIndex < line.Cells.Count ? ParseCopies(CellText(line.Cells[copyIndex])) : 1;
            if (copies is < 1 or > 500) issues.Add(new(line.SourceRow, "Cópias", "Cópias inválidas; use 1–500."));
            totalCopies += copies is >= 1 and <= 500 ? copies : 0;
            result.Add(new(line.SourceRow, values, copies, issues));
        }
        if (totalCopies > 2000) throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
        return result;
    }

    public static bool TryParseDecimal(object? value, out decimal number)
    { try { number = ParseDecimal(CellText(value)); return true; } catch (Exception ex) when (ex is FormatException or OverflowException) { number = 0; return false; } }

    private static decimal ParseDecimal(string text)
    {
        text = text.Replace("R$", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (text.Length == 0) throw new FormatException();
        return decimal.TryParse(text, NumberStyles.Number, Pt, out var pt) ? pt : decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);
    }

    private static int ParseCopies(string text) =>
        string.IsNullOrWhiteSpace(text) ? 1 : int.TryParse(text, NumberStyles.Integer, Pt, out var copies) ? copies : 501;

    private static DateOnly ParseDate(string text)
    {
        text = text.Trim();
        var datePart = text.Length >= 10 ? text[..10].Trim() : text;
        if (DateOnly.TryParseExact(datePart, "dd/MM/yyyy", Pt, DateTimeStyles.None, out var date)) return date;
        throw new FormatException();
    }

    public static string CellText(object? value) => value switch
    {
        null => "",
        DateTime date => date.ToString("dd/MM/yyyy", Pt),
        double number => number.ToString(Pt),
        decimal number => number.ToString(Pt),
        IFormattable formattable => formattable.ToString(null, Pt) ?? "",
        _ => value.ToString()?.Trim() ?? ""
    };
}

public sealed class BatchService
{
    public PrintBatch Create(IEnumerable<PrintItem> selection, PlateTemplate template, DateOnly saleDate)
    {
        PlateRules.ValidateTemplate(template);
        var items = selection.ToList();
        if (items.Count == 0) throw new InvalidOperationException("Selecione ao menos um produto.");
        if (items.Any(x => x.Copies is < 1 or > 500) || items.Sum(x => x.Copies) > 2000)
            throw new InvalidOperationException("Use 1–500 cópias por item e até 2.000 placas por lote.");

        if (items.GroupBy(x => x.Product.Code)
            .Any(g => g.Count() > 1))
        {
            throw new InvalidOperationException(
                "Há mais de uma condição para o mesmo produto. " +
                "Selecione apenas uma."
            );
        }

        foreach (var item in items)
        {
            PlateRules.ValidateItem(
                item.Product,
                saleDate,
                template
            );
        }

        var snapshot =
            JsonSerializer.Deserialize<PlateTemplate>(
                JsonSerializer.Serialize(template)
            )!;

        return new PrintBatch(
            Guid.NewGuid().ToString("N"),
            DateTimeOffset.Now,
            saleDate,
            snapshot,
            items
        );
    }

    public PrintBatch CreateSpreadsheet(
        IEnumerable<SpreadsheetPlateRow> rows,
        PlateTemplate template,
        DateOnly saleDate)
    {
        PlateRules.ValidateTemplate(template);
        var valid = rows.Where(x => x.Issues.Count == 0).ToList();
        if (valid.Count == 0) throw new InvalidOperationException("Nenhuma linha válida para gerar o lote.");
        if (valid.Any(x => x.Copies is < 1 or > 500))
            throw new InvalidOperationException("Use 1–500 cópias por placa.");
        if (valid.Sum(x => x.Copies) > 2000)
            throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
        var snapshot = JsonSerializer.Deserialize<PlateTemplate>(JsonSerializer.Serialize(template))!;
        var resolved = valid.Select(x => new ResolvedPlateItem(
            new Dictionary<string, string>(x.Values, StringComparer.OrdinalIgnoreCase),
            x.Copies)).ToList();
        return new PrintBatch(Guid.NewGuid().ToString("N"), DateTimeOffset.Now, saleDate,
            snapshot, [], "spreadsheet", resolved);
    }
}

public sealed record PageMargins(double Top, double Right, double Bottom, double Left)
{
    public static PageMargins All(double value) => new(value, value, value, value);
    public bool IsFinite => double.IsFinite(Top) && double.IsFinite(Right) && double.IsFinite(Bottom) && double.IsFinite(Left);
}

public static class Pagination
{
    public static (int Columns, int Rows) Grid(
        double pageWidthMm,
        double pageHeightMm,
        double margin,
        double gap,
        PlateTemplate template
    ) => Grid(pageWidthMm, pageHeightMm, PageMargins.All(margin), gap, template);

    public static (int Columns, int Rows) Grid(
        double pageWidthMm,
        double pageHeightMm,
        PageMargins margins,
        double gap,
        PlateTemplate template
    )
    {
        if (!margins.IsFinite || !double.IsFinite(gap))
            throw new InvalidOperationException(
                "Margens e espaçamento precisam ser números válidos."
            );

        var columns = Math.Max(1, (int)Math.Floor(
            (pageWidthMm - margins.Left - margins.Right + gap) / (template.WidthMm + gap)));

        var rows = Math.Max(1, (int)Math.Floor(
            (pageHeightMm - margins.Top - margins.Bottom + gap) / (template.HeightMm + gap)));

        return (columns, rows);
    }
}