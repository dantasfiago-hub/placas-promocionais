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
    List<SectorInfo> Sectors();
    void SaveSector(SectorInfo sector);
    void DeleteSector(string id);
    void MoveSector(string id, int direction);
    void SetProductSector(string code, string? sectorId);
    void SetProductSectorBulk(IReadOnlyCollection<string> codes, string? sectorId);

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


    List<PlateTemplate> Templates();

    void SaveTemplate(PlateTemplate template);

    void DeleteTemplate(string id);
    LayoutColumnMap? ColumnMap(string layoutId);
    void SaveColumnMap(LayoutColumnMap map);
    void DeleteColumnMap(string layoutId);

    void SaveHistory(
        PrintBatch batch,
        string status,
        string detail
    );

    List<HistoryEntry> History();

    void Backup(string path);
}

public sealed record LayoutColumnMap(
    string LayoutId,
    IReadOnlyList<LayoutColumnPair> Columns,
    string CopiesMode,
    int CopiesValue,
    string? CopiesColumn,
    string EmptyFieldPolicy);
public sealed record LayoutColumnPair(string Column, string Field);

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

public enum SpreadsheetFieldFormat { Auto, Text, Number, Currency, Date }

public sealed record SpreadsheetMapping(string Field, int? ColumnIndex, SpreadsheetFieldFormat Format, bool Required);
public sealed record SpreadsheetLine(int SourceRow, IReadOnlyList<object?> Cells);
public sealed record SpreadsheetIssue(int SourceRow, string Field, string Message, bool IsWarning = false);
public sealed record SpreadsheetPlateRow(
    int SourceRow,
    IReadOnlyDictionary<string, string> Values,
    int Copies,
    IReadOnlyList<SpreadsheetIssue> Issues,
    string? SectorName = null,
    bool SectorMapped = false);
public sealed record SpreadsheetColumnSuggestion(int ColumnIndex, double Confidence, string Reason);
public enum SpreadsheetCopiesMode { OneForAll, Fixed, Column }
public enum EmptyFieldPolicy { IgnoreLine, PrintBlank }
public sealed record SpreadsheetResolveOptions(
    SpreadsheetCopiesMode CopiesMode,
    int CopiesValue,
    int? CopiesColumn,
    EmptyFieldPolicy EmptyFieldPolicy);
public sealed record SpreadsheetResolvedLine(
    int SourceRow,
    IReadOnlyDictionary<string, string> Values,
    int Copies,
    IReadOnlyList<SpreadsheetIssue> Issues,
    bool Selected,
    string Status)
{
    public bool IsValid => Issues.All(issue => issue.IsWarning);
}
public sealed record SpreadsheetResolveSummary(
    IReadOnlyList<SpreadsheetResolvedLine> Rows,
    int ReadyPlates,
    int IgnoredRows,
    int CutTexts);

public static class SpreadsheetMapper
{
    public static List<string> FieldsFor(PlateTemplate template) =>
        PlateRules.FieldsUsed(template).Where(field => !PlateRules.IsBatchField(template, field))
            .Append("setor").Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    public static readonly IReadOnlyDictionary<string, string[]> Synonyms =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["preco"] = ["preco", "valor", "r$", "preco oferta", "preco venda", "valor final"],
            ["preco_normal"] = ["preco normal", "valor normal", "preco regular", "preco de"],
            ["descricao"] = ["descricao", "produto", "nome", "item"],
            ["validade"] = ["validade", "data termino", "data de termino", "ate", "vencimento", "fim"],
            ["inicio"] = ["inicio", "data inicio", "data de inicio", "vigencia inicio"],
            ["codigo"] = ["codigo", "cod", "sku", "ean"],
            ["condicao"] = ["condicao", "oferta"],
            ["quantidade"] = ["quantidade", "qtd"],
            ["subdescricao"] = ["subdescricao", "complemento"],
            ["familia"] = ["familia"],
            ["descricao_familia"] = ["descricao familia"],
            ["setor"] = ["setor", "departamento"]
        };

    public static string NormalizeHeader(string value)
    {
        var normalized = value.Normalize(System.Text.NormalizationForm.FormD);
        var chars = normalized.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).Select(char.ToLowerInvariant);
        return new string(chars.Where(char.IsLetterOrDigit).ToArray());
    }

    public static int? SuggestColumn(IReadOnlyList<string> headers, string field)
    {
        var sourceField = NormalizeHeader(field) switch
        {
            "iniciocurto" => "inicio",
            "validadecurta" => "validade",
            _ => field
        };
        var aliases = Synonyms.TryGetValue(sourceField, out var known) ? known : [sourceField];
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
        var exact = headers.ToList().FindIndex(header => NormalizeHeader(header) == NormalizeHeader(field));
        return exact >= 0
            ? exact : null;
    }

    public static IReadOnlyDictionary<string, SpreadsheetColumnSuggestion> SuggestMappings(
        IReadOnlyList<string> headers,
        IReadOnlyList<SpreadsheetLine> sampleLines,
        IReadOnlyList<string> fields,
        IReadOnlyList<LayoutColumnPair>? remembered = null)
    {
        var suggestions = new Dictionary<string, SpreadsheetColumnSuggestion>(StringComparer.OrdinalIgnoreCase);
        var usedNature = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (remembered is not null)
        {
            foreach (var (columnName, field) in remembered)
            {
                if (!fields.Contains(field, StringComparer.OrdinalIgnoreCase)) continue;
                var rememberedIndex = headers.ToList().FindIndex(header =>
                    NormalizeHeader(header) == NormalizeHeader(columnName));
                if (rememberedIndex >= 0 && !suggestions.ContainsKey(field))
                {
                    suggestions[field] = new(rememberedIndex, 1, "Mapeamento lembrado");
                    usedNature[NormalizeHeader(headers[rememberedIndex])] = Nature(field);
                }
            }
        }
        foreach (var field in fields)
        {
            if (suggestions.ContainsKey(field)) continue;
            var suggested = SuggestColumn(headers, field);
            if (suggested is { } columnIndex
                && (!usedNature.TryGetValue(NormalizeHeader(headers[columnIndex]), out var used)
                    || used == Nature(field)))
            {
                suggestions[field] = new(columnIndex, .99, "Nome da coluna");
                usedNature[NormalizeHeader(headers[columnIndex])] = Nature(field);
            }
        }
        foreach (var field in fields)
        {
            if (suggestions.ContainsKey(field)) continue;
            var best = headers.Select((header, index) => (header, index))
                .Where(x => !usedNature.TryGetValue(NormalizeHeader(x.header), out var nature) || nature == Nature(field))
                .Select(x => (x.index, score: ContentConfidence(field, x.index, sampleLines)))
                .OrderByDescending(x => x.score).FirstOrDefault();
            if (best.score >= .85)
            {
                suggestions[field] = new(best.index, best.score, "Conteúdo das primeiras linhas");
                usedNature[NormalizeHeader(headers[best.index])] = Nature(field);
            }
        }
        return suggestions;
    }

    private static string Nature(string field) => NormalizeHeader(field) switch
    {
        "preco" or "preconormal" => "money",
        "inicio" or "validade" or "iniciocurto" or "validadecurta" => "date",
        "descricao" or "subdescricao" or "descricaofamilia" => "text",
        "codigo" => "code",
        _ => NormalizeHeader(field)
    };

    private static double ContentConfidence(string field, int column, IReadOnlyList<SpreadsheetLine> lines)
    {
        var values = lines.Take(50).Select(x => column < x.Cells.Count ? x.Cells[column] : null)
            .Where(x => !string.IsNullOrWhiteSpace(CellText(x))).ToList();
        if (values.Count < 3) return 0;
        var normalized = NormalizeHeader(field);
        var money = values.Count(IsCurrencyShaped) / (double)values.Count;
        var dates = values.Count(IsDateValue) / (double)values.Count;
        var text = values.Count(x => x is string s && s.Trim().Length >= 12) / (double)values.Count;
        if (normalized is "preco" or "preconormal") return money;
        if (normalized is "validade" or "inicio" or "validadecurta" or "iniciocurto") return dates;
        if (normalized is "descricao" or "subdescricao" or "descricaofamilia") return text;
        return 0;
    }

    private static bool IsMoneyValue(object? value)
    {
        if (value is DateTime) return false;
        return TryParseDecimal(value, out _);
    }

    private static bool IsCurrencyShaped(object? value)
    {
        if (!IsMoneyValue(value)) return false;
        if (value is string text)
            return text.Contains("R$", StringComparison.OrdinalIgnoreCase)
                || text.Contains(',') || text.Count(character => character == '.') == 1
                    && text[(text.LastIndexOf('.') + 1)..].Length is 1 or 2;
        if (value is double number) return number % 1 != 0;
        if (value is decimal decimalNumber) return decimalNumber % 1 != 0;
        return false;
    }

    private static bool IsDateValue(object? value)
    {
        if (value is DateTime) return true;
        if (value is double number) return number > 20_000 && number < 80_000;
        if (value is decimal decimalNumber) return decimalNumber > 20_000 && decimalNumber < 80_000;
        if (value is int intNumber) return intNumber > 20_000 && intNumber < 80_000;
        var text = CellText(value);
        return DateOnly.TryParseExact(text.Length >= 10 ? text[..10] : text, "dd/MM/yyyy", Pt, DateTimeStyles.None, out _);
    }

    public static SpreadsheetResolveSummary ResolveLines(
        IReadOnlyList<SpreadsheetLine> lines,
        IReadOnlyList<SpreadsheetMapping> mappings,
        SpreadsheetResolveOptions options,
        Func<SpreadsheetResolvedLine, IReadOnlyList<SpreadsheetIssue>>? validateRow = null)
    {
        var rows = new List<SpreadsheetResolvedLine>();
        foreach (var line in lines)
        {
            var resolved = Resolve([line], mappings, options.CopiesMode == SpreadsheetCopiesMode.Column ? options.CopiesColumn : null)[0];
            var issues = resolved.Issues.ToList();
            if (options.CopiesMode == SpreadsheetCopiesMode.Fixed
                && options.CopiesValue is < 1 or > 500)
                issues.Add(new(line.SourceRow, "Cópias", "Use de 1 a 500 cópias por placa."));
            var copies = options.CopiesMode switch
            {
                SpreadsheetCopiesMode.OneForAll => 1,
                SpreadsheetCopiesMode.Fixed => options.CopiesValue,
                _ => resolved.Copies
            };
            if (options.CopiesMode == SpreadsheetCopiesMode.Column
                && options.CopiesColumn is null)
                issues.Add(new(line.SourceRow, "Cópias", "Escolha a coluna de cópias."));
            var emptyRequired = issues.Any(x => x.Message == "Campo obrigatório vazio.");
            if (emptyRequired && options.EmptyFieldPolicy == EmptyFieldPolicy.PrintBlank)
                issues.RemoveAll(x => x.Message == "Campo obrigatório vazio.");
            else if (emptyRequired)
                issues.Add(new(line.SourceRow, "Linha", "Linha ignorada porque um campo obrigatório está vazio."));
            var hasMappedEmptyField = mappings.Any(mapping =>
                NormalizeHeader(mapping.Field) != "setor"
                && mapping.ColumnIndex is { } index
                && (index >= line.Cells.Count || string.IsNullOrWhiteSpace(CellText(line.Cells[index]))));
            if (hasMappedEmptyField && options.EmptyFieldPolicy == EmptyFieldPolicy.IgnoreLine
                && !issues.Any(issue => issue.Field == "Linha"))
                issues.Add(new(line.SourceRow, "Linha", "Linha ignorada porque um campo mapeado está vazio."));
            if (validateRow is not null && issues.All(issue => issue.IsWarning))
                issues.AddRange(validateRow(new SpreadsheetResolvedLine(line.SourceRow, resolved.Values, copies, issues, true, "")));
            var selected = issues.All(issue => issue.IsWarning);
            rows.Add(new(line.SourceRow, resolved.Values, copies, issues, selected,
                selected ? (issues.Count == 0 ? "Pronta" : string.Join("; ", issues.Select(x => x.Message).Distinct()))
                    : string.Join("; ", issues.Where(issue => !issue.IsWarning).Select(x => x.Message).Distinct())));
        }
        var ready = rows.Where(x => x.Selected).Sum(x => x.Copies);
        var cut = rows.Count(x => x.Issues.Any(issue => issue.Message.Contains("não cabe", StringComparison.OrdinalIgnoreCase)));
        var tooMany = ready > 2000;
        if (tooMany)
            rows = rows.Select(row => row.Selected
                ? row with { Selected = false, Status = "Limite excedido: máximo de 2.000 placas." }
                : row).ToList();
        return new(rows, tooMany ? 0 : ready, rows.Count(x => !x.Selected), cut);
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
                if (NormalizeHeader(mapping.Field) == "codigo" && raw is double or decimal or int or long)
                    issues.Add(new(line.SourceRow, mapping.Field,
                        "A planilha guarda o código como número; zeros à esquerda não podem ser recuperados.", true));
                if (mapping.Required && string.IsNullOrWhiteSpace(text))
                { issues.Add(new(line.SourceRow, mapping.Field, "Campo obrigatório vazio.")); continue; }
                if (string.IsNullOrWhiteSpace(text)) { values[mapping.Field] = ""; continue; }
                try
                {
                    if (mapping.Format == SpreadsheetFieldFormat.Auto && HasAmbiguousFormat(mapping.Field, [raw]))
                    {
                        issues.Add(new(line.SourceRow, mapping.Field, "Formato ambíguo; escolha o formato manualmente."));
                        values[mapping.Field] = text;
                        continue;
                    }
                    var format = mapping.Format == SpreadsheetFieldFormat.Auto
                        ? DetectFormat(mapping.Field, [raw]) : mapping.Format;
                    if (mapping.Format == SpreadsheetFieldFormat.Auto)
                    {
                        var kind = NormalizeHeader(mapping.Field);
                        var invalid = kind switch
                        {
                            "preco" or "preconormal" or "quantidade" => !TryParseDecimal(raw, out _),
                            "validade" or "inicio" or "validadecurta" or "iniciocurto" => !IsDateValue(raw),
                            _ => false
                        };
                        if (invalid)
                        {
                            issues.Add(new(line.SourceRow, mapping.Field,
                                kind is "validade" or "inicio" or "validadecurta" or "iniciocurto"
                                    ? "Data inválida; escolha o formato ou corrija a célula."
                                    : "Valor numérico inválido; escolha o formato ou corrija a célula."));
                            values[mapping.Field] = text;
                            continue;
                        }
                    }
                    values[mapping.Field] = format switch
                    {
                        SpreadsheetFieldFormat.Text => text,
                        SpreadsheetFieldFormat.Number => ParseDecimal(text).ToString("0.########", Pt),
                        SpreadsheetFieldFormat.Currency => ParseDecimal(text).ToString("C2", Pt),
                        SpreadsheetFieldFormat.Date => ParseDate(raw).ToString(IsShortDateField(mapping.Field) ? "dd/MM" : "dd/MM/yyyy", Pt),
                        _ => text
                    };
                }
                catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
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

    public static SpreadsheetFieldFormat DetectFormat(string field, IReadOnlyList<object?> values)
    {
        var populated = values.Where(x => !string.IsNullOrWhiteSpace(CellText(x))).Take(50).ToList();
        if (populated.Count == 0) return SpreadsheetFieldFormat.Text;
        var kind = NormalizeHeader(field);
        if (kind is "codigo" or "sku" or "ean") return SpreadsheetFieldFormat.Text;
        if (kind is "validade" or "inicio" or "validadecurta" or "iniciocurto" or "datatermino" or "datainicio")
            return populated.All(IsDateValue) ? SpreadsheetFieldFormat.Date : SpreadsheetFieldFormat.Text;
        if (kind is "preco" or "preconormal")
            return populated.All(IsMoneyValue) ? SpreadsheetFieldFormat.Currency : SpreadsheetFieldFormat.Text;
        if (kind is "quantidade" or "qtd" or "copias")
            return populated.All(x => TryParseDecimal(x, out _)) ? SpreadsheetFieldFormat.Number : SpreadsheetFieldFormat.Text;
        if (populated.All(IsDateValue)) return SpreadsheetFieldFormat.Date;
        if (populated.All(IsMoneyValue)
            && populated.Any(value => value is string text && text.Contains("R$", StringComparison.OrdinalIgnoreCase)))
            return SpreadsheetFieldFormat.Currency;
        if (populated.All(x => TryParseDecimal(x, out _))) return SpreadsheetFieldFormat.Number;
        return SpreadsheetFieldFormat.Text;
    }

    public static string FormatExample(string field, object? value, SpreadsheetFieldFormat format)
    {
        if (value is null || string.IsNullOrWhiteSpace(CellText(value))) return "";
        var detected = format == SpreadsheetFieldFormat.Auto
            ? DetectFormat(field, [value]) : format;
        try
        {
            return detected switch
            {
                SpreadsheetFieldFormat.Currency => ParseDecimal(CellText(value)).ToString("C2", Pt),
                SpreadsheetFieldFormat.Number => ParseDecimal(CellText(value)).ToString("0.########", Pt),
                SpreadsheetFieldFormat.Date => ParseDate(value).ToString(IsShortDateField(field) ? "dd/MM" : "dd/MM/yyyy", Pt),
                _ => CellText(value)
            };
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
        {
            return $"⚠ {CellText(value)}";
        }
    }

    public static bool HasAmbiguousFormat(string field, IReadOnlyList<object?> values)
    {
        if (NormalizeHeader(field) is not ("preco" or "preconormal" or "quantidade" or "codigo")) return false;
        return values.Take(50).Any(value =>
        {
            if (value is not string text || !text.Contains('.') || text.Contains(',')) return false;
            var digits = text[(text.LastIndexOf('.') + 1)..];
            return digits.Length == 3 && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out _);
        });
    }

    private static bool IsShortDateField(string field) =>
        NormalizeHeader(field) is "iniciocurto" or "validadecurta";

    private static decimal ParseDecimal(string text)
    {
        text = text.Replace("R$", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (text.Length == 0) throw new FormatException();
        if (text.Contains(','))
            return decimal.Parse(text, NumberStyles.Number, Pt);
        return decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);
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

    private static DateOnly ParseDate(object? value)
    {
        if (value is DateTime date) return DateOnly.FromDateTime(date);
        if (value is double serial) return DateOnly.FromDateTime(DateTime.FromOADate(serial));
        if (value is decimal decimalSerial && decimalSerial is >= 1 and <= 2_958_465)
            return DateOnly.FromDateTime(DateTime.FromOADate((double)decimalSerial));
        if (value is int intSerial && intSerial is >= 1 and <= 2_958_465)
            return DateOnly.FromDateTime(DateTime.FromOADate(intSerial));
        if (value is long longSerial && longSerial is >= 1 and <= 2_958_465)
            return DateOnly.FromDateTime(DateTime.FromOADate(longSerial));
        var text = CellText(value).Trim();
        if (text.Length >= 10 && DateOnly.TryParseExact(text[..10], "dd/MM/yyyy", Pt, DateTimeStyles.None, out var parsed))
            return parsed;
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
    public static bool IsAggregatePlate(PriceItem item) =>
        item.Id.StartsWith("family:", StringComparison.Ordinal) || IsGroupPlate(item);

    private static bool IsGroupPlate(PriceItem item) =>
        item.Id.StartsWith("group:", StringComparison.Ordinal) && item.Code.StartsWith("grupo:", StringComparison.Ordinal);

    public static List<PriceItem> EditDescriptions(IStore store, IEnumerable<PriceItem> items,
        PriceItem original, string description, string? subDescription, string? familyDescription, string? groupDescription)
    {
        description = description.Trim();
        if (description.Length == 0) throw new InvalidOperationException("A descrição do produto não pode ficar vazia.");
        subDescription = string.IsNullOrWhiteSpace(subDescription) ? null : subDescription.Trim();
        familyDescription = familyDescription?.Trim();
        groupDescription = groupDescription?.Trim() ?? "";
        var updateFamily = !string.IsNullOrWhiteSpace(original.Family) && !string.IsNullOrEmpty(familyDescription)
            && familyDescription != original.FamilyDescription;
        var updateGroup = original.Source == SourceKind.Promotion && !string.IsNullOrWhiteSpace(original.GroupCode)
            && groupDescription != (original.GroupDescription ?? "");
        if (updateGroup && groupDescription.Length == 0)
            throw new InvalidOperationException("A descrição do grupo não pode ficar vazia.");

        if (updateFamily) store.SaveFamily(new FamilyInfo(original.Family!, familyDescription!));
        if (updateGroup) store.SaveGroupDescription(original.GroupCode!, groupDescription);
        if (!IsAggregatePlate(original))
            store.SaveItem(original with
            {
                Description = description, SubDescription = subDescription,
                GroupDescription = updateGroup ? groupDescription : original.GroupDescription
            });

        var familyKey = updateFamily ? FamilyCode.Key(original.Family!) : null;
        var groupKey = updateGroup ? FamilyCode.Key(original.GroupCode!) : null;
        return items.Select(item =>
        {
            if (item.Id == original.Id)
                item = item with { Description = description, SubDescription = subDescription };
            if (familyKey is not null && !string.IsNullOrWhiteSpace(item.Family) && FamilyCode.Key(item.Family) == familyKey)
            {
                if (item.Id.StartsWith("family:", StringComparison.Ordinal) && item.Description == item.FamilyDescription)
                    item = item with { Description = familyDescription! };
                item = item with { FamilyDescription = familyDescription };
            }
            if (groupKey is not null && item.Source == SourceKind.Promotion
                && !string.IsNullOrWhiteSpace(item.GroupCode) && FamilyCode.Key(item.GroupCode) == groupKey)
            {
                if (IsGroupPlate(item))
                    item = item with { Description = groupDescription, FamilyDescription = groupDescription };
                item = item with { GroupDescription = groupDescription };
            }
            return item;
        }).ToList();
    }

    public PrintBatch Create(IEnumerable<PrintItem> selection, PlateTemplate template, DateOnly saleDate,
        IReadOnlyList<SectorInfo>? sectors = null, string? offerTitle = null)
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

        var ordered = sectors is null ? items : items
            .OrderBy(x => SectorOrdering.Rank(x.Product.SectorName, sectors))
            .ThenBy(x => x.Product.Description, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var snapshot =
            JsonSerializer.Deserialize<PlateTemplate>(
                JsonSerializer.Serialize(template)
            )!;

        return new PrintBatch(
            Guid.NewGuid().ToString("N"),
            DateTimeOffset.Now,
            saleDate,
            snapshot,
            ordered,
            OfferTitle: PlateRules.OfferTitleFor(snapshot, offerTitle)
        );
    }

    public PrintBatch CreateSpreadsheet(
        IEnumerable<SpreadsheetPlateRow> rows,
        PlateTemplate template,
        DateOnly saleDate,
        IReadOnlyList<SectorInfo>? sectors = null,
        bool sortBySector = false,
        string? offerTitle = null)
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
            x.Copies,
            x.SectorName,
            x.SourceRow.ToString(CultureInfo.InvariantCulture))).ToList();
        if (sortBySector && sectors is not null)
            resolved = resolved
                .OrderBy(x => SectorOrdering.Rank(x.SectorName, sectors))
                .ThenBy(x => x.Values.TryGetValue("descricao", out var description) ? description : "", StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        return new PrintBatch(Guid.NewGuid().ToString("N"), DateTimeOffset.Now, saleDate,
            snapshot, [], "spreadsheet", resolved, PlateRules.OfferTitleFor(snapshot, offerTitle));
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
