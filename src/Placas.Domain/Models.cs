using System.Globalization;
using System.Text.RegularExpressions;

namespace Placas.Domain;

public static class ProductCode
{
    public static string Normalize(string raw)
    {
        var value = raw.Trim();
        if (!Regex.IsMatch(value, @"^\d+$"))
            throw new FormatException($"Código inválido: {raw}");
        return value.TrimStart('0') is { Length: > 0 } key ? key : "0";
    }
}

public static class FamilyCode
{
    public static string Key(string raw)
    {
        var value = raw.Trim();
        if (value.Length > 0 && value.All(char.IsDigit))
            return value.TrimStart('0') is { Length: > 0 } key ? key : "0";
        return value.ToUpperInvariant();
    }
}

public sealed record FamilyInfo(string Code, string Description);
public sealed record SectorInfo(string Id, string Name, int SortOrder);

public static class SectorOrdering
{
    public static int Compare(string? left, string? right, IReadOnlyList<SectorInfo> sectors)
    {
        var leftRank = Rank(left, sectors);
        var rightRank = Rank(right, sectors);
        if (leftRank != rightRank) return leftRank.CompareTo(rightRank);
        if (leftRank == int.MaxValue) return 0;
        return string.Compare(left, right, StringComparison.CurrentCultureIgnoreCase);
    }

    public static int Rank(string? name, IReadOnlyList<SectorInfo> sectors)
    {
        if (string.IsNullOrWhiteSpace(name)) return int.MaxValue;
        var match = sectors.FirstOrDefault(x =>
            string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase));
        return match is null ? int.MaxValue - 1 : match.SortOrder;
    }
}

public static class ImageSources
{
    public const string Product = "";                       
    public const string Family = "@familia";                
    public const string ProductOrFamily = "@produto-familia"; 
    public static bool IsDynamic(string? source) => string.IsNullOrWhiteSpace(source) || source.StartsWith('@');
}

public sealed record ImageInfo(string Id, string Name, int Bytes, byte[] Thumbnail, int ProductCount, int LayoutCount, int FamilyCount = 0);

public enum SourceKind { Catalog, Offer, Promotion }
public enum QuantityRule { Pending, UnitPrice, BundleTotal }
public sealed record PriceItem(
    string Id, string Code, string DisplayCode, string Description,
    decimal Price, decimal? NormalPrice, DateOnly? Start, DateOnly? End,
    SourceKind Source, string? GroupCode, decimal Quantity,
    QuantityRule Rule, string FileName, string Sheet, int Row, string? Family = null,
    string? SubDescription = null, string? FamilyDescription = null, string? GroupDescription = null,
    string? ImageId = null, string? FamilyImageId = null, string? SectorName = null);

public sealed record ImportIssue(string Sheet, int Row, string Message);
public sealed record ImportBatch(string Hash, string FileName, List<PriceItem> Items, List<ImportIssue> Issues,
    List<FamilyInfo>? Families = null);
public sealed record PrintItem(PriceItem Product, int Copies);
public sealed record ResolvedPlateItem(
    IReadOnlyDictionary<string, string> Values,
    int Copies,
    string? SectorName = null,
    string? Key = null);
public sealed record PrintBatch(string Id, DateTimeOffset CreatedAt, DateOnly SaleDate,
    PlateTemplate Template, List<PrintItem> Items,
    string BatchType = "catalog",
    List<ResolvedPlateItem>? ResolvedItems = null,
    string? OfferTitle = null)
{
    // Uma reimpressão deve ter sua própria entrada, mesmo ao carregar uma planilha do histórico.
    public PrintBatch ForSubmission(DateTimeOffset sentAt) =>
        this with { Id = Guid.NewGuid().ToString("N"), CreatedAt = sentAt };

    public IEnumerable<(PlateData Data, int Copies)> Plates()
    {
        var fields = new BatchFields(Template, CreatedAt, OfferTitle);
        if (BatchType == "spreadsheet" && ResolvedItems is not null)
            return ResolvedItems.Select(row => (fields.ForRow(row.Values), row.Copies));
        return Items.Select(item => (fields.ForProduct(item.Product), item.Copies));
    }
}
public sealed record HistoryEntry(string Id, string CreatedAt, string Status, string Detail, PrintBatch Batch);

public sealed class BatchFields
{
    private readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

    public BatchFields(PlateTemplate template, DateTimeOffset instant, string? offerTitle)
    {
        foreach (var field in PlateRules.FieldsUsed(template).Where(field => PlateRules.IsBatchField(template, field)))
            values[field] = field.ToLowerInvariant() switch
            {
                "titulo_oferta" => offerTitle ?? "",
                "data_impressao" => instant.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                "hora_impressao" => instant.ToString("HH:mm", CultureInfo.InvariantCulture),
                _ => throw new InvalidOperationException($"Campo de lote desconhecido: {field}")
            };
    }

    public PlateData ForProduct(PriceItem item) =>
        Merge(PlateData.CatalogValues(item), item.ImageId, item.FamilyImageId);

    // A seleção para impressão usa a identidade do dicionário original da linha.
    public PlateData ForRow(IReadOnlyDictionary<string, string> row) =>
        Merge(new Dictionary<string, string>(row, StringComparer.OrdinalIgnoreCase));

    private PlateData Merge(Dictionary<string, string> target, string? imageId = null, string? familyImageId = null)
    {
        foreach (var (field, value) in values) target[field] = value;
        return new PlateData(target, imageId, familyImageId);
    }
}

public sealed class PlateData
{
    private readonly IReadOnlyDictionary<string, string> values;

    public PlateData(IReadOnlyDictionary<string, string> values, string? imageId = null, string? familyImageId = null)
    {
        this.values = values;
        ImageId = imageId;
        FamilyImageId = familyImageId;
    }

    public string? ImageId { get; }
    public string? FamilyImageId { get; }

    public string Get(string field) =>
        values.TryGetValue(field, out var value) ? value : "";

    public IReadOnlyDictionary<string, string> Snapshot() =>
        new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);

    public static PlateData Catalog(PriceItem item) => new(CatalogValues(item), item.ImageId, item.FamilyImageId);

    internal static Dictionary<string, string> CatalogValues(PriceItem item)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var condition = item.Quantity <= 1 ? "" : item.Rule switch
        {
            QuantityRule.BundleTotal => $"{item.Quantity.ToString("0.##", pt)} unidades por {item.Price.ToString("C2", pt)}",
            QuantityRule.UnitPrice => $"Preço por unidade na compra de {item.Quantity.ToString("0.##", pt)}",
            _ => "CONDIÇÃO NÃO CONFIRMADA"
        };
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["descricao"] = item.Description,
            ["codigo"] = item.DisplayCode,
            ["preco"] = item.Price.ToString("N2", pt),
            ["preco_normal"] = item.NormalPrice?.ToString("N2", pt) ?? "",
            ["inicio"] = item.Start?.ToString("dd/MM/yyyy") ?? "",
            ["validade"] = item.End?.ToString("dd/MM/yyyy") ?? "",
            ["condicao"] = condition,
            ["quantidade"] = item.Quantity.ToString("0.##", pt),
            ["familia"] = item.Family ?? "",
            ["subdescricao"] = item.SubDescription ?? "",
            ["descricao_familia"] = item.FamilyDescription ?? "",
            ["inicio_curto"] = item.Start?.ToString("dd/MM") ?? "",
            ["validade_curta"] = item.End?.ToString("dd/MM") ?? ""
        };
    }
}

public static class PlateShapes
{
    public const string Rectangle = "rectangle";
    public const string RoundedRectangle = "rounded-rectangle";
    public const string Ellipse = "ellipse";
    public const string Line = "line";
    public const string Triangle = "triangle";
    public const string Arrow = "arrow";
    public const string Star = "star";

    // The values are normalized to the unit geometry. Using different X/Y
    // radii keeps the rendered corner radius circular after non-uniform scaling.
    public static (double RadiusX, double RadiusY) RoundedRectangleRadii(double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "As dimensões devem ser maiores que zero.");

        var shortestSide = Math.Min(width, height);
        return (
            0.20 * (shortestSide / width),
            0.20 * (shortestSide / height));
    }

    public static bool IsShape(string? shape) => shape is Rectangle or RoundedRectangle or Ellipse or Line or Triangle or Arrow or Star;
}

public sealed class PlateTextStyle
{
    public int Start { get; set; }
    public int Length { get; set; }
    public string? FontFamily { get; set; }
    public double? FontSize { get; set; }
    public string? Foreground { get; set; }
    public bool? Bold { get; set; }
    public bool? Italic { get; set; }
    public bool? Underline { get; set; }
}

public static class PlateTextFormatting
{
    public static List<PlateTextStyle> Apply(
        IReadOnlyList<PlateTextStyle> styles, int textLength, int start, int length, Action<PlateTextStyle> change)
    {
        start = Math.Clamp(start, 0, textLength);
        var end = Math.Clamp(start + length, start, textLength);
        if (start == end) return styles.Select(Clone).ToList();

        var boundaries = new SortedSet<int> { 0, textLength, start, end };
        foreach (var style in styles)
        {
            boundaries.Add(Math.Clamp(style.Start, 0, textLength));
            boundaries.Add(Math.Clamp(style.Start + style.Length, 0, textLength));
        }

        var points = boundaries.ToArray();
        var result = new List<PlateTextStyle>();
        for (var index = 0; index < points.Length - 1; index++)
        {
            var segmentStart = points[index];
            var segmentEnd = points[index + 1];
            if (segmentEnd <= segmentStart) continue;

            var source = styles.FirstOrDefault(style =>
                style.Start <= segmentStart && style.Start + style.Length >= segmentEnd);
            var segment = source is null
                ? new PlateTextStyle()
                : Clone(source);
            segment.Start = segmentStart;
            segment.Length = segmentEnd - segmentStart;
            if (segmentStart >= start && segmentEnd <= end) change(segment);
            if (!HasOverrides(segment)) continue;
            if (result.Count > 0 && result[^1].Start + result[^1].Length == segment.Start && SameStyle(result[^1], segment))
                result[^1].Length += segment.Length;
            else
                result.Add(segment);
        }
        return result;
    }

    public static List<PlateTextStyle> Clear(
        IReadOnlyList<PlateTextStyle> styles, Action<PlateTextStyle> clear)
    {
        var result = new List<PlateTextStyle>();
        foreach (var style in styles.OrderBy(style => style.Start).Select(Clone))
        {
            clear(style);
            if (!HasOverrides(style)) continue;
            if (result.Count > 0 && result[^1].Start + result[^1].Length == style.Start && SameStyle(result[^1], style))
                result[^1].Length += style.Length;
            else
                result.Add(style);
        }
        return result;
    }

    public static List<PlateTextStyle> Remap(
        IReadOnlyList<PlateTextStyle> styles, string previousText, string updatedText)
    {
        var prefix = 0;
        while (prefix < previousText.Length && prefix < updatedText.Length && previousText[prefix] == updatedText[prefix])
            prefix++;

        var suffix = 0;
        while (suffix < previousText.Length - prefix && suffix < updatedText.Length - prefix &&
               previousText[previousText.Length - 1 - suffix] == updatedText[updatedText.Length - 1 - suffix])
            suffix++;

        var previousEditEnd = previousText.Length - suffix;
        var updatedEditEnd = updatedText.Length - suffix;
        var delta = updatedEditEnd - previousEditEnd;
        if (previousEditEnd == prefix && updatedEditEnd > prefix)
        {
            var inherited = styles.FirstOrDefault(style => style.Start < prefix && style.Start + style.Length >= prefix);
            var result = styles.Select(Clone).ToList();
            if (inherited is not null)
            {
                var matching = result.First(style => style.Start == inherited.Start && style.Length == inherited.Length);
                matching.Length += updatedEditEnd - prefix;
            }
            foreach (var style in result.Where(style => inherited is null || style.Start != inherited.Start))
                if (style.Start >= prefix) style.Start += delta;
            return result;
        }

        var remapped = new List<PlateTextStyle>();
        foreach (var style in styles)
        {
            var styleEnd = style.Start + style.Length;
            if (style.Start < prefix)
            {
                var leftEnd = Math.Min(styleEnd, prefix);
                if (leftEnd > style.Start)
                {
                    var left = Clone(style);
                    left.Length = leftEnd - left.Start;
                    remapped.Add(left);
                }
            }
            if (styleEnd > previousEditEnd)
            {
                var rightStart = Math.Max(style.Start, previousEditEnd);
                var right = Clone(style);
                right.Start = rightStart + delta;
                right.Length = styleEnd - rightStart;
                remapped.Add(right);
            }
        }
        return remapped.OrderBy(style => style.Start).ToList();
    }

    public static PlateTextStyle Clone(PlateTextStyle style) => new()
    {
        Start = style.Start, Length = style.Length, FontFamily = style.FontFamily, FontSize = style.FontSize,
        Foreground = style.Foreground, Bold = style.Bold, Italic = style.Italic, Underline = style.Underline
    };

    private static bool HasOverrides(PlateTextStyle style) =>
        style.FontFamily is not null || style.FontSize is not null || style.Foreground is not null ||
        style.Bold is not null || style.Italic is not null || style.Underline is not null;

    private static bool SameStyle(PlateTextStyle left, PlateTextStyle right) =>
        left.FontFamily == right.FontFamily && left.FontSize == right.FontSize && left.Foreground == right.Foreground &&
        left.Bold == right.Bold && left.Italic == right.Italic && left.Underline == right.Underline;
}

public sealed class PlateElement
{
    public string Text { get; set; } = "{descricao}";
    public double X { get; set; } = 5;
    public double Y { get; set; } = 30;
    public double Width { get; set; } = 90;
    public double Height { get; set; } = 30;
    public double RotationDegrees { get; set; }
    public double FontSize { get; set; } = 24;
    public double MinFontSize { get; set; } = 9;
    public string Foreground { get; set; } = "#111827";
    public string Background { get; set; } = "#00FFFFFF";
    public bool Bold { get; set; } = true;
    public bool Italic { get; set; } = false;
    public bool Underline { get; set; }
    public string FontFamily { get; set; } = "Segoe UI";
    public string TextAlign { get; set; } = "Center";
    public List<PlateTextStyle> TextStyles { get; set; } = [];
    public string Shape { get; set; } = "";
    public double StrokeWidth { get; set; } = 1;
    public bool IsImage { get; set; } = false;
    public string ImageId { get; set; } = ""; 
}

public sealed class PlateTemplate
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Oferta compacta";
    public double WidthMm { get; set; } = 95;
    public double HeightMm { get; set; } = 135;
    public string Background { get; set; } = "#FFF03B";
    public List<PlateElement> Elements { get; set; } = [];
    public List<string> CustomFields { get; set; } = [];

    public static PlateTemplate Default() => new()
    {
        Elements = [
            new() { Text = "OFERTA", X = 0, Y = 0, Width = 95, Height = 24,
                FontSize = 38, Foreground = "#FFFFFF", Background = "#D71920" },
            new() { Text = "{descricao}", X = 5, Y = 29, Width = 85, Height = 27, FontSize = 24 },
            new() { Text = "{preco}", X = 4, Y = 68, Width = 87, Height = 33, FontSize = 62 },
            new() { Text = "{condicao}", X = 4, Y = 103, Width = 87, Height = 13, FontSize = 13 },
            new() { Text = "{validade}", X = 4, Y = 119, Width = 87, Height = 8, FontSize = 10 },
            new() { Text = "Cód. {codigo}", X = 4, Y = 128, Width = 87, Height = 5, FontSize = 9 },
            new() { Text = "{subdescricao}", X = 5, Y = 57, Width = 85, Height = 9, FontSize = 12, MinFontSize = 7, Foreground = "#374151", Bold = false }
        ]
    };
}

public static class PlateRules
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    public static readonly string[] BatchTokens = ["titulo_oferta", "data_impressao", "hora_impressao"];
    public static readonly string[] Tokens = ["descricao", "codigo", "preco", "preco_normal", "inicio",
        "validade", "condicao", "quantidade", "familia", "subdescricao", "descricao_familia",
        "inicio_curto", "validade_curta", .. BatchTokens];
    public static bool IsBatchField(PlateTemplate template, string field) =>
        BatchTokens.Contains(field, StringComparer.OrdinalIgnoreCase)
        && !(template.CustomFields ?? []).Any(name => string.Equals(name?.Trim(), field, StringComparison.OrdinalIgnoreCase));
    public static bool UsesOfferTitle(PlateTemplate template) =>
        IsBatchField(template, "titulo_oferta") && FieldsUsed(template).Contains("titulo_oferta", StringComparer.OrdinalIgnoreCase);
    public static string? OfferTitleFor(PlateTemplate template, string? title)
    {
        if (string.IsNullOrWhiteSpace(title) || !UsesOfferTitle(template)) return null;
        title = title.Trim();
        if (title.Length > 40) throw new InvalidOperationException("Use até 40 caracteres no tipo de oferta/promoção.");
        return title;
    }
    public static IReadOnlySet<string> AllowedFields(PlateTemplate template) =>
        new HashSet<string>(Tokens.Concat(template.CustomFields ?? []).Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
    public static IReadOnlyList<string> FieldsUsed(PlateTemplate template) =>
        template.Elements.Where(x => !x.IsImage && string.IsNullOrEmpty(x.Shape))
            .SelectMany(x => Regex.Matches(x.Text ?? "", @"\{([^{}]+)\}")
                .Select(match => match.Groups[1].Value.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    public static void ValidateTemplate(PlateTemplate template)
    {
        if (template.SchemaVersion != 1 || string.IsNullOrWhiteSpace(template.Name))
            throw new InvalidOperationException("Modelo sem nome ou versão não suportada.");
        if (!double.IsFinite(template.WidthMm) || !double.IsFinite(template.HeightMm) ||
            template.WidthMm <= 0 || template.HeightMm <= 0)
            throw new InvalidOperationException("Largura e altura do modelo devem ser números maiores que zero.");
        if (template.Elements is null || template.Elements.Count < 1)
            throw new InvalidOperationException("O modelo deve conter pelo menos 1 elemento.");
        ValidateColor(template.Background);
        foreach (var e in template.Elements)
        {
            if (new[] { e.X, e.Y, e.Width, e.Height, e.RotationDegrees, e.FontSize, e.MinFontSize, e.StrokeWidth }.Any(x => !double.IsFinite(x)) ||
                e.Width <= 0 || e.Height <= 0 || e.FontSize <= 0 || e.MinFontSize <= 0)
                throw new InvalidOperationException("Largura, altura e tamanhos de fonte devem ser números maiores que zero.");
            if (e.StrokeWidth < 0 || (!string.IsNullOrEmpty(e.Shape) && !PlateShapes.IsShape(e.Shape)))
                throw new InvalidOperationException("Forma ou espessura de contorno inválida.");
            if (e.IsImage && !string.IsNullOrEmpty(e.Shape))
                throw new InvalidOperationException("Um elemento não pode ser imagem e forma ao mesmo tempo.");
            if (e.TextStyles is null)
                throw new InvalidOperationException("A formatação do texto está inválida.");
            ValidateColor(e.Foreground); ValidateColor(e.Background);
            foreach (var style in e.TextStyles)
            {
                if (style.Start < 0 || style.Length <= 0 || style.Start + style.Length > (e.Text ?? "").Length ||
                    style.FontSize is { } size && (!double.IsFinite(size) || size <= 0) ||
                    style.FontFamily is not null && string.IsNullOrWhiteSpace(style.FontFamily))
                    throw new InvalidOperationException("A formatação do texto contém um intervalo ou tamanho inválido.");
                if (style.Foreground is not null) ValidateColor(style.Foreground);
            }
            if (e.TextStyles.OrderBy(style => style.Start).Zip(e.TextStyles.OrderBy(style => style.Start).Skip(1))
                .Any(pair => pair.First.Start + pair.First.Length > pair.Second.Start))
                throw new InvalidOperationException("Os intervalos de formatação do texto não podem se sobrepor.");
            var allowed = AllowedFields(template);
            foreach (Match match in Regex.Matches(e.IsImage || !string.IsNullOrEmpty(e.Shape) ? "" : e.Text ?? "", @"\{([^{}]+)\}"))
                if (!allowed.Contains(match.Groups[1].Value))
                    throw new InvalidOperationException($"Campo desconhecido: {match.Value}");
        }
    }

    private static void ValidateColor(string color)
    {
        if (!Regex.IsMatch(color ?? "", @"^#([0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))
            throw new InvalidOperationException("Use cores hexadecimais como #FFF03B.");
    }

    public static void ValidateItem(PriceItem item, DateOnly saleDate, PlateTemplate template)
    {
        if (item.Price <= 0) throw new InvalidOperationException($"{item.DisplayCode}: preço ausente ou zerado.");
        if (template.Elements.Any(x => !x.IsImage && string.IsNullOrEmpty(x.Shape) && x.Text.Contains("{preco_normal}")) &&
            (item.NormalPrice is null || item.NormalPrice <= item.Price))
            throw new InvalidOperationException($"{item.DisplayCode}: preço normal ausente ou menor/igual ao promocional.");
        if (item.Quantity > 1 && !template.Elements.Any(x => !x.IsImage && string.IsNullOrEmpty(x.Shape) &&
            (x.Text.Contains("{condicao}") || x.Text.Contains("{quantidade}"))))
            throw new InvalidOperationException("Promoções por quantidade exigem {condicao} ou {quantidade} no layout.");
        
    }

    public static string Resolve(string text, PriceItem item)
    {
        return Resolve(text, PlateData.Catalog(item));
    }

    public static string Resolve(string text, PlateData data)
    {
        return Regex.Replace(text, @"\{([^{}]+)\}", match => data.Get(match.Groups[1].Value));
    }

    public static bool TextFitsInElement(PlateElement element, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;
        var width = element.Width * 96 / 25.4;
        var height = element.Height * 96 / 25.4;
        var charsPerLine = Math.Max(1, width / (element.MinFontSize * 0.58));
        var lines = text.Split('\n').Sum(part =>
            Math.Max(1, (int)Math.Ceiling(Math.Max(1, part.Length) / charsPerLine)));
        var lineHeight = element.MinFontSize * 1.25;
        return lines * lineHeight <= height;
    }
}
