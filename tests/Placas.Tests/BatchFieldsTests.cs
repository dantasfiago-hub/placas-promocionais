using System.Text.Json;
using Microsoft.Data.Sqlite;
using Placas.Application;
using Placas.Domain;
using Placas.Infrastructure;
using Xunit;

namespace Placas.Tests;

public class BatchFieldsTests
{
    private static readonly PriceItem Product = new("offer:1", "1", "000001", "Arroz", 5m, 7m,
        null, null, SourceKind.Offer, null, 1, QuantityRule.UnitPrice, "teste.xls", "Aba", 2);
    private static readonly DateOnly SaleDate = new(2026, 10, 19);
    private static readonly DateTimeOffset SentAt = new(2027, 1, 3, 23, 59, 58, TimeSpan.FromHours(-3));
    private const string Fields = "{titulo_oferta}|{data_impressao}|{hora_impressao}";
    private static PlateTemplate Layout(string text = Fields) => new() { Elements = [new() { Text = text }] };

    [Fact]
    public void OneLocalInstantAndTitleApplyToEveryProductAndCopy()
    {
        var other = Product with { Id = "offer:2", Code = "2", DisplayCode = "2", ImageId = "img", FamilyImageId = "family" };
        var batch = new BatchService().Create([new(Product, 2), new(other, 3)], Layout(), SaleDate,
            offerTitle: "  Saldão  ").ForSubmission(SentAt);
        var plates = batch.Plates().SelectMany(x => Enumerable.Repeat(x.Data, x.Copies)).ToList();
        Assert.Equal(5, plates.Count);
        Assert.All(plates, data => Assert.Equal("Saldão|03/01/2027|23:59", PlateRules.Resolve(Fields, data)));
        Assert.Equal("img", plates.Last().ImageId);
        Assert.Equal("family", plates.Last().FamilyImageId);
        Assert.Equal(SaleDate, batch.SaleDate);
        Assert.Equal(SentAt, batch.CreatedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyTitleIsBlankAndOptional(string? title)
    {
        var batch = new BatchService().Create([new(Product, 1)], Layout(), SaleDate, offerTitle: title);
        Assert.Null(batch.OfferTitle);
        var data = Assert.Single(batch.Plates()).Data;
        Assert.Empty(PlateRules.Resolve("{titulo_oferta}", data));
        Assert.Equal("Arroz", PlateRules.Resolve("{titulo_oferta}{descricao}", data));
    }

    [Fact]
    public void TitleUsesOnlyTextElementsAndAcceptsUpToFortyCharacters()
    {
        var template = Layout("{descricao}");
        template.Elements.Add(new() { IsImage = true, Text = Fields });
        template.Elements.Add(new() { Shape = PlateShapes.Rectangle, Text = Fields });
        var batch = new BatchService().Create([new(Product, 1)], template, SaleDate, offerTitle: "Ignorado");
        Assert.False(PlateRules.UsesOfferTitle(template));
        Assert.Null(batch.OfferTitle);
        var data = Assert.Single(batch.Plates()).Data;
        Assert.Equal("Arroz", PlateRules.Resolve("{descricao}", data));
        Assert.Equal("||", PlateRules.Resolve(Fields, data));

        template.Elements[0].Text = "Hoje {TITULO_OFERTA}";
        Assert.True(PlateRules.UsesOfferTitle(template));
        var limit = new string('A', 40);
        Assert.Equal(limit, PlateRules.OfferTitleFor(template, limit));
        Assert.Throws<InvalidOperationException>(() => PlateRules.OfferTitleFor(template, limit + "A"));
    }

    [Fact]
    public void SpreadsheetKeepsOriginalValuesAndDoesNotMapAutomaticFields()
    {
        var template = Layout("{subdescricao} " + Fields);
        Assert.Equal(["subdescricao", "setor"], SpreadsheetMapper.FieldsFor(template));
        var row = new Dictionary<string, string> { ["subdescricao"] = "5 kg" };
        var batch = new BatchService().CreateSpreadsheet([new(2, row, 3, []), new(3, row, 1, [])],
            template, SaleDate, offerTitle: "Oferta").ForSubmission(SentAt);
        var first = batch.ResolvedItems![0].Values;
        var unmarked = new HashSet<IReadOnlyDictionary<string, string>>(ReferenceEqualityComparer.Instance) { first };
        Assert.All(batch.Plates(), plate =>
            Assert.Equal("5 kg Oferta|03/01/2027|23:59", PlateRules.Resolve(template.Elements[0].Text, plate.Data)));
        Assert.Single(row);
        Assert.Single(first);
        Assert.Same(first, batch.ResolvedItems[0].Values);
        Assert.Single(batch.ResolvedItems, item => !unmarked.Contains(item.Values));
    }

    [Fact]
    public void LegacyCustomFieldsKeepTheirNamesAndCellValuesAcrossReprints()
    {
        var template = Layout();
        template.CustomFields = ["TITULO_OFERTA", "data_impressao", "hora_impressao"];
        Assert.False(PlateRules.UsesOfferTitle(template));
        Assert.Equal(["titulo_oferta", "data_impressao", "hora_impressao", "setor"], SpreadsheetMapper.FieldsFor(template));
        var values = new Dictionary<string, string>
        {
            ["titulo_oferta"] = "Do arquivo", ["data_impressao"] = "Ontem", ["hora_impressao"] = "Manhã"
        };
        var batch = new BatchService().CreateSpreadsheet([new(2, values, 1, [])], template, SaleDate, offerTitle: "Outro");
        var copy = JsonSerializer.Deserialize<PrintBatch>(JsonSerializer.Serialize(batch))!.ForSubmission(SentAt);
        Assert.Equal(template.CustomFields, copy.Template.CustomFields);
        Assert.Null(copy.OfferTitle);
        Assert.Equal("Do arquivo|Ontem|Manhã", PlateRules.Resolve(Fields, Assert.Single(copy.Plates()).Data));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HistoryKeepsTheSubmittedInstantAndAReprintHasItsOwnTime(bool spreadsheet)
    {
        WithStore(store =>
        {
            var service = new BatchService();
            var preview = spreadsheet
                ? service.CreateSpreadsheet([new(2, new Dictionary<string, string>(), 2, [])], Layout(), SaleDate, offerTitle: "Feira")
                : service.Create([new(Product, 2)], Layout(), SaleDate, offerTitle: "Feira");
            var sent = preview.ForSubmission(SentAt);
            store.SaveHistory(sent, "Envio iniciado", "PDF");
            store.SaveHistory(sent, "Enviado à fila", "PDF");
            var entry = Assert.Single(store.History());
            Assert.True(SentAt.EqualsExact(entry.Batch.CreatedAt));
            Assert.Equal(SentAt.ToString("O"), entry.CreatedAt);
            Assert.Equal("Feira", entry.Batch.OfferTitle);
            var copy = entry.Batch.ForSubmission(SentAt.AddMinutes(2));
            Assert.NotEqual(sent.Id, copy.Id);
            Assert.Equal("Feira|04/01/2027|00:01", PlateRules.Resolve(Fields, Assert.Single(copy.Plates()).Data));
            store.SaveHistory(copy, "Enviado à fila", "PDF");
            Assert.Equal(2, store.History().Count);
            var original = Assert.Single(store.History(), item => item.Id == sent.Id).Batch;
            Assert.Equal("Feira|03/01/2027|23:59", PlateRules.Resolve(Fields, Assert.Single(original.Plates()).Data));
        });
    }

    [Fact]
    public void OldSpreadsheetHistoryCanBeReprintedWithoutAnOfferTitle()
    {
        var old = JsonSerializer.Deserialize<PrintBatch>("""
            {"Id":"anterior","CreatedAt":"2026-09-08T08:00:00-03:00","SaleDate":"2026-09-08",
             "Template":{"Name":"Anterior","Elements":[{"Text":"{descricao} {subdescricao}"}]},
             "Items":[],"BatchType":"spreadsheet",
             "ResolvedItems":[{"Values":{"descricao":"Arroz","subdescricao":"Tipo 1"},"Copies":2}]}
            """)!;
        Assert.Null(old.OfferTitle);
        var copy = old.ForSubmission(SentAt);
        var plate = Assert.Single(copy.Plates());
        Assert.Equal(2, plate.Copies);
        Assert.Equal("Arroz Tipo 1", PlateRules.Resolve(copy.Template.Elements[0].Text, plate.Data));
    }

    [Fact]
    public void ProductSubDescriptionCanBeSetAndClearedAndBothEditsSurviveReimport()
    {
        WithStore(store =>
        {
            store.Import(new("original", "original.xls", [Product], []));
            var edited = Assert.Single(BatchService.EditDescriptions(store, [Product], Product,
                "Arroz integral", "  5 kg  ", "", ""));
            Assert.Equal("5 kg", edited.SubDescription);
            Assert.Equal("5 kg", Assert.Single(store.Search("", null)).SubDescription);
            var imported = Product with { SubDescription = "Do relatório", Price = 6m };
            store.Import(new("new", "nova.xls", [imported], []));
            var saved = Assert.Single(store.Search("", null));
            Assert.Equal(6m, saved.Price);
            Assert.Equal("Arroz integral", saved.Description);
            Assert.Equal("5 kg", saved.SubDescription);
            var cleared = Assert.Single(BatchService.EditDescriptions(store, [saved], saved, saved.Description, "  ", "", ""));
            Assert.Null(cleared.SubDescription);
            store.Import(new("another", "outra.xls", [imported, imported with { Id = "catalog:1", Source = SourceKind.Catalog }], []));
            var conditions = store.Search("", null);
            Assert.Equal(2, conditions.Count);
            Assert.All(conditions, item => Assert.Null(item.SubDescription));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AggregateSubDescriptionStaysOnOnePlate(bool group)
    {
        WithStore(store =>
        {
            var first = Product with { Source = SourceKind.Promotion, Family = "8", FamilyDescription = "Grãos",
                GroupCode = "15", GroupDescription = "Combos", SubDescription = "Pacote", SectorName = "Mercearia" };
            var second = first with { Id = "promo:2", Code = "2", DisplayCode = "2", SubDescription = "Caixa" };
            store.Import(new("promo", "promo.xls", [first, second], []));
            var plate = group ? GroupPlates.Build([first, second]) : FamilyPlates.Build([first, second]);
            var revised = BatchService.EditDescriptions(store, [first, second, plate], plate,
                plate.Description, "Só nesta placa", plate.FamilyDescription, plate.GroupDescription);
            Assert.Equal(first, revised[0]);
            Assert.Equal(second, revised[1]);
            Assert.Equal(plate with { SubDescription = "Só nesta placa" }, revised[2]);
            var saved = store.Search("", null).OrderBy(x => x.Code).ToList();
            Assert.Equal(["Pacote", "Caixa"], saved.Select(item => item.SubDescription));
            var cleared = BatchService.EditDescriptions(store, revised, revised[2],
                plate.Description, "", plate.FamilyDescription, plate.GroupDescription);
            Assert.Null(cleared[2].SubDescription);
        });
    }

    private static void WithStore(Action<SqliteStore> test)
    {
        var directory = Directory.CreateTempSubdirectory();
        try { test(new SqliteStore(Path.Combine(directory.FullName, "test.db"))); }
        finally { SqliteConnection.ClearAllPools(); directory.Delete(true); }
    }
}
