using Placas.Application;
using Placas.Domain;
using Placas.Infrastructure;
using Placas.Rendering;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Placas.Tests;

public class CoreTests
{
    private static PriceItem Item(decimal price = 5.69m) => new("offer:1", "1", "000001", "Produto teste", price, 7.99m,
        new(2026, 1, 1), new(2026, 12, 31), SourceKind.Offer, null, 1, QuantityRule.UnitPrice, "fixture.xls", "Sheet0", 2);
    private static DateOnly Date => new(2026, 10, 19);

    [Fact] public void ImportManagementRemovesOnlyExpiredAndPreservesCatalog()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var expired = Item() with { Id = "expired", End = new DateOnly(2026, 3, 1) };
            var current = Item() with { Id = "current", End = new DateOnly(2026, 12, 31) };
            var catalog = Item() with { Id = "catalog", Source = SourceKind.Catalog, End = null };
            Assert.True(store.Import(new ImportBatch("old-hash", "offer.xlsx", [expired, current], [])));
            Assert.True(store.Import(new ImportBatch("catalog-hash", "database.xlsx", [catalog], [])));
            Assert.Equal(1, store.CountExpired(new DateOnly(2026, 10, 20)));
            Assert.Equal(1, store.DeleteExpired(new DateOnly(2026, 10, 20)));
            Assert.Equal(2, store.Search("", null).Count);
            Assert.Equal(1, store.DeleteImport("old-hash"));
            Assert.Single(store.Search("", null));
            Assert.Equal(SourceKind.Catalog, store.Search("", null)[0].Source);
            Assert.Single(store.ListImports(), x => x.Managed);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }


    [Fact] public void QuantityAndFamilyTokensResolve()
    {
        var template = PlateTemplate.Default();
        template.Elements[3].Text = "{quantidade}X";
        PlateRules.ValidateTemplate(template);
        var product = Item() with { Quantity = 5, Family = "BEBIDAS", Source = SourceKind.Promotion, Rule = QuantityRule.UnitPrice };
        Assert.Equal("5X - BEBIDAS", PlateRules.Resolve("{quantidade}X - {familia}", product));
        Assert.NotNull(new BatchService().Create([new(product, 1)], template, Date));
    }

    [Fact] public void TemplateRotationIsSerializedAndValidated()
    {
        var template = PlateTemplate.Default();
        template.Elements[0].RotationDegrees = 37.5;
        var copy = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(
            System.Text.Json.JsonSerializer.Serialize(template))!;
        Assert.Equal(37.5, copy.Elements[0].RotationDegrees);
        PlateRules.ValidateTemplate(copy);
        copy.Elements[0].RotationDegrees = double.NaN;
        Assert.Throws<InvalidOperationException>(() => PlateRules.ValidateTemplate(copy));
    }

    [Fact] public void ManualCrudPreservesEditedProduct()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var product = Item() with { Id = "manual:1", Family = "MERCEARIA" };
            store.SaveItem(product);
            Assert.Equal("MERCEARIA", Assert.Single(store.Search("000001", null)).Family);
            store.SaveItem(product with { Description = "Outro nome", Quantity = 2 });
            Assert.Equal(2, Assert.Single(store.Search("Outro nome", null)).Quantity);
            store.DeleteItem(product.Id);
            var retained = Assert.Single(store.Search("", null));
            Assert.Equal(SourceKind.Catalog, retained.Source);
            Assert.Equal("Outro nome", retained.Description);
            Assert.Equal("MERCEARIA", retained.Family);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ProductSearchPagesReturnAllMatchingItemsAndFamilies()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var items = Enumerable.Range(1, 505)
                .Select(index => Item() with
                {
                    Id = $"item:{index}",
                    Code = index.ToString(),
                    DisplayCode = index.ToString("D6"),
                    Description = $"Produto {index}",
                    Family = $"Família {index % 5}"
                }).ToList();
            store.Import(new ImportBatch("pages", "pages.xlsx", items, []));

            var firstPage = store.SearchPage("", null, 0, 200);
            var secondPage = store.SearchPage("", null, 200, 200);
            var finalPage = store.SearchPage("", null, 400, 200);

            Assert.Equal(200, firstPage.Count);
            Assert.Equal(200, secondPage.Count);
            Assert.Equal(105, finalPage.Count);
            Assert.Equal(505, firstPage.Concat(secondPage).Concat(finalPage).Select(x => x.Id).Distinct().Count());
            Assert.Equal(5, store.SearchFamilies("", null).Count);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }


    [Fact] public void CatalogFamilyIsAppliedToOfferImportedLater()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.Import(new ImportBatch("catalog-family", "base.xlsx",
                [Item() with { Id = "cat", Source = SourceKind.Catalog, Family = "LATICÍNIOS" }], []));
            store.Import(new ImportBatch("offer-family", "oferta.xlsx",
                [Item() with { Id = "off", Family = null }], []));
            Assert.Equal("LATICÍNIOS", store.Search("", SourceKind.Offer).Single().Family);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void CodesNormalizeWithoutLosingOriginal()
    {
        Assert.Equal("10486", ProductCode.Normalize("010486"));
        Assert.Equal("0", ProductCode.Normalize("000"));
        Assert.Throws<FormatException>(() => ProductCode.Normalize("12A"));
    }

    [Fact] public void SectorOrderUsesRegisteredOrderThenDescriptionAndUnassignedLast()
    {
        var sectors = new List<SectorInfo>
        {
            new("b", "Bebidas", 0),
            new("m", "Mercearia", 1)
        };
        var items = new[]
        {
            new PrintItem(Item() with { Id = "m2", Code = "2", DisplayCode = "2", Description = "Z", SectorName = "Mercearia" }, 1),
            new PrintItem(Item() with { Id = "u", Code = "3", DisplayCode = "3", Description = "A", SectorName = null }, 1),
            new PrintItem(Item() with { Id = "b2", Code = "4", DisplayCode = "4", Description = "B", SectorName = "Bebidas" }, 1),
            new PrintItem(Item() with { Id = "b1", Code = "5", DisplayCode = "5", Description = "A", SectorName = "Bebidas" }, 1),
            new PrintItem(Item() with { Id = "x", Code = "6", DisplayCode = "6", Description = "X", SectorName = "Desconhecido" }, 1)
        };
        var batch = new BatchService().Create(items, PlateTemplate.Default(), Date, sectors);
        Assert.Equal(["b1", "b2", "m2", "x", "u"], batch.Items.Select(x => x.Product.Id));
    }

    [Fact] public void SpreadsheetSectorSortIsOptionalAndUnknownSectorGoesBeforeUnassigned()
    {
        var sectors = new List<SectorInfo> { new("b", "Bebidas", 0), new("m", "Mercearia", 1) };
        var rows = new[]
        {
            new SpreadsheetPlateRow(1, new Dictionary<string,string> { ["descricao"] = "Z", ["setor"] = "Mercearia" }, 1, [], "Mercearia", true),
            new SpreadsheetPlateRow(2, new Dictionary<string,string> { ["descricao"] = "A", ["setor"] = "Bebidas" }, 1, [], "Bebidas", true),
            new SpreadsheetPlateRow(3, new Dictionary<string,string> { ["descricao"] = "X", ["setor"] = "Desconhecido" }, 1, [], "Desconhecido", true),
            new SpreadsheetPlateRow(4, new Dictionary<string,string> { ["descricao"] = "Sem setor" }, 1, [], null, true)
        };
        var sorted = new BatchService().CreateSpreadsheet(rows, PlateTemplate.Default(), Date, sectors, true);
        Assert.Equal(["A", "Z", "X", "Sem setor"], sorted.ResolvedItems!.Select(x => x.Values["descricao"]));

        var preserved = new BatchService().CreateSpreadsheet(rows, PlateTemplate.Default(), Date, sectors, false);
        Assert.Equal(["Z", "A", "X", "Sem setor"], preserved.ResolvedItems!.Select(x => x.Values["descricao"]));
    }

    [Fact] public void SectorAssignmentPersistsAcrossReimportAndDeleteLeavesUnassigned()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.SaveSector(new SectorInfo("mercearia", "Mercearia", 0));
            store.Import(new ImportBatch("h1", "a.xlsx", [Item() with { Id = "offer:1" }], []));
            store.SetProductSector("000001", "mercearia");
            store.Import(new ImportBatch("h2", "b.xlsx",
                [Item() with { Id = "offer:2", Price = 6.99m }], []));

            Assert.Equal("Mercearia", Assert.Single(store.Search("000001", null), x => x.Id == "offer:2").SectorName);
            store.DeleteSector("mercearia");
            Assert.Null(Assert.Single(store.Search("000001", null), x => x.Id == "offer:2").SectorName);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void SectorNamesAreUniqueAndMoveChangesOrder()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.SaveSector(new SectorInfo("a", "Bebidas", 0));
            store.SaveSector(new SectorInfo("b", "Mercearia", 1));
            Assert.Throws<InvalidOperationException>(() =>
                store.SaveSector(new SectorInfo("c", "bebidas", 2)));
            store.MoveSector("b", -1);
            Assert.Equal(["b", "a"], store.Sectors().Select(x => x.Id));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void V3MigrationPreservesProductsLayoutsAndHistory()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "test.db");
        try
        {
            var store = new SqliteStore(path);
            store.Import(new ImportBatch("h", "a.xlsx", [Item()], []));
            var batch = new BatchService().Create([new(Item(), 1)], PlateTemplate.Default(), Date);
            store.SaveHistory(batch, "Teste", "migração");
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            using (var db = new Microsoft.Data.Sqlite.SqliteConnection(
                new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path }.ToString()))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = """
                    DROP TABLE product_sectors;
                    DROP TABLE sectors;
                    PRAGMA user_version=2;
                    """;
                command.ExecuteNonQuery();
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            var migrated = new SqliteStore(path);
            Assert.Equal(3, GetUserVersion(path));
            Assert.Equal("Produto teste", Assert.Single(migrated.Search("000001", null)).Description);
            Assert.NotEmpty(migrated.Templates());
            Assert.Single(migrated.History());
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    private static int GetUserVersion(string path)
    {
        using var db = new Microsoft.Data.Sqlite.SqliteConnection(
            new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = path }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        return Convert.ToInt32(command.ExecuteScalar());
    }
    [Fact] public void ParsesHierarchyAndDoesNotTreatGroupAsProduct()
    {
        object?[][] rows = [
            ["Código", "Descrição", "Data Início", "Data Término", "Valor Final", "Quantidade"],
            ["024803", "SORVETE", "30/09/2026 - QUA", "31/12/2026 - QUI", "", 2],
            ["", "051210 - SORV KIBON MINI", "", "", 10d, ""]
        ];
        var batch = VrImporter.ParseRows(rows, "test.xlsx", "Sheet0", "a")!;
        Assert.Empty(batch.Issues); var item = Assert.Single(batch.Items);
        Assert.Equal("51210", item.Code); Assert.Equal("24803", item.GroupCode);
        Assert.Equal(2m, item.Quantity); Assert.Equal(QuantityRule.UnitPrice, item.Rule);
        Assert.Equal(new DateOnly(2026, 12, 31), item.End);
    }
    [Fact] public void InvalidGroupDoesNotLeakPreviousGroup()
    {
        object?[][] rows = [
            ["Código", "Descrição", "Data Início", "Data Término", "Valor Final", "Quantidade"],
            ["1", "Valid", "01/01/2026", "31/12/2026", "", 1],
            ["2", "Bad", "not a date", "31/12/2026", "", 1],
            ["", "003 - orphan", "", "", 10, ""]
        ];
        var batch = VrImporter.ParseRows(rows, "test.xlsx", "Sheet0", "a")!;
        Assert.Empty(batch.Items); Assert.Equal(2, batch.Issues.Count);
    }
    [Fact] public void FindsReorderedHeadersAndBrazilianDecimal()
    {
        object?[][] rows = [["Relatório"], ["Descrição", "Preço Venda", "Produto"], ["Teste", "1.234,56", "001"]];
        var batch = VrImporter.ParseRows(rows, "test.xlsx", "Sheet0", "a")!;
        Assert.Equal(1234.56m, Assert.Single(batch.Items).Price);
    }
    [Fact] public void DuplicateConditionsAreRejectedInsteadOfOverwritten()
    {
        object?[][] rows = [["Produto", "Descrição", "Preço Venda"], [1, "A", 10], [1, "B", 20]];
        var batch = VrImporter.ParseRows(rows, "test.xlsx", "Sheet0", "a")!;
        Assert.Empty(batch.Items); Assert.Equal(2, batch.Issues.Count);
    }
    [Fact] public void ZeroPriceCannotPrint()
        => Assert.Throws<InvalidOperationException>(() => new BatchService().Create([new(Item(0), 1)], PlateTemplate.Default(), Date));
    [Fact] public void ExpiredOfferCanPrint()
        => new BatchService().Create([new(Item(), 1)], PlateTemplate.Default(), new(2027, 1, 1));
    [Fact] public void PendingPromotionCanPrintAsUnitPrice()
        => new BatchService().Create([new(Item() with { Source = SourceKind.Promotion, Quantity = 2, Rule = QuantityRule.Pending }, 1)], PlateTemplate.Default(), Date);
    [Fact] public void QuantityConditionMustBeVisible()
    {
        var template = PlateTemplate.Default(); template.Elements.RemoveAll(x => x.Text.Contains("{condicao}"));
        Assert.Throws<InvalidOperationException>(() => new BatchService().Create([new(Item() with { Quantity = 2, Rule = QuantityRule.BundleTotal }, 1)], template, Date));
    }
    [Fact] public void DoesNotInventNormalPrice()
    {
        var template = PlateTemplate.Default(); template.Elements[1].Text = "De {preco_normal}";
        Assert.Throws<InvalidOperationException>(() => new BatchService().Create([new(Item() with { NormalPrice = null }, 1)], template, Date));
    }
    [Fact] public void ConflictingConditionsCannotEnterSameBatch()
        => Assert.Throws<InvalidOperationException>(() => new BatchService().Create([new(Item(), 1), new(Item() with { Id = "other" }, 1)], PlateTemplate.Default(), Date));
    [Fact] public void SnapshotIsIndependentOfTemplateEdits()
    {
        var template = PlateTemplate.Default();
        var batch = new BatchService().Create([new(Item(), 3)], template, Date);
        template.Elements[0].Text = "Changed";
        Assert.Equal("OFERTA", batch.Template.Elements[0].Text); Assert.Equal(3, batch.Items[0].Copies);
    }

    // Antes: PageFitErrorExplainsExactOverflowAndCorrection (lançava exceção).
    // Agora uma placa maior que o papel ocupa 1 posição por página, sem erro.
    [Fact] public void OversizedPlateStillGetsOneSlotPerPage()
    {
        var plate = PlateTemplate.Default();
        plate.WidthMm = 150;
        plate.HeightMm = 210;
        Assert.Equal((1, 1), Pagination.Grid(148, 210, 5, 0, plate));
    }

    [Fact] public void FourCompactSignsFitA4ButFullA6GetsOneSlot()
    {
        Assert.Equal((2, 2), Pagination.Grid(210, 297, 7, 3, PlateTemplate.Default()));
        var fullA6 = PlateTemplate.Default(); fullA6.WidthMm = 105; fullA6.HeightMm = 148;
        Assert.Equal((1, 1), Pagination.Grid(210, 297, 7, 3, fullA6));
    }

    [Fact] public void GridRejectsNonFiniteMargins()
        => Assert.Throws<InvalidOperationException>(() => Pagination.Grid(210, 297, double.NaN, 3, PlateTemplate.Default()));

    // Antes: TemplateRejectsOutOfBoundsAndUnknownFields.
    [Fact] public void TemplateRejectsUnknownFieldsAndNonPositiveSizes()
    {
        var template = PlateTemplate.Default();
        template.Elements[0].Text = "{inexistente}";
        Assert.Throws<InvalidOperationException>(() => PlateRules.ValidateTemplate(template));

        template = PlateTemplate.Default();
        template.Elements[0].Width = 0;
        Assert.Throws<InvalidOperationException>(() => PlateRules.ValidateTemplate(template));

        template = PlateTemplate.Default();
        template.Elements[0].X = 100; // fora da placa: agora é permitido
        PlateRules.ValidateTemplate(template);

        template = PlateTemplate.Default();
        template.WidthMm = 5000; // sem limite máximo de dimensão
        PlateRules.ValidateTemplate(template);
    }

    [Fact] public void ItalicDefaultsToFalseAndSurvivesSnapshot()
    {
        var template = PlateTemplate.Default();
        Assert.All(template.Elements, e => Assert.False(e.Italic));

        template.Elements[1].Italic = true;
        var batch = new BatchService().Create([new(Item(), 1)], template, Date);
        Assert.True(batch.Template.Elements[1].Italic);
        Assert.False(batch.Template.Elements[0].Italic);
    }

    [Fact] public void OldTemplateJsonWithoutItalicStillLoads()
    {
        var json = """{"SchemaVersion":1,"Name":"Antigo","WidthMm":95,"HeightMm":135,"Background":"#FFF03B","Elements":[{"Text":"{descricao}","X":5,"Y":30,"Width":90,"Height":30,"FontSize":24,"MinFontSize":9,"Foreground":"#111827","Background":"#00FFFFFF","Bold":true}]}""";
        var template = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(json)!;
        Assert.False(template.Elements[0].Italic);
        PlateRules.ValidateTemplate(template);
    }

    [Fact] public void SqliteImportIsIdempotentAndPreservesExactDecimalsAndHistory()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            var store = new SqliteStore(Path.Combine(directory, "test.db"));
            var item = Item(2.2735m);
            var import = new ImportBatch("same-hash", "fixture.xls", [item], []);
            Assert.True(store.Import(import)); Assert.False(store.Import(import));
            Assert.Equal(2.2735m, Assert.Single(store.Search("000001", null)).Price);
            var template = PlateTemplate.Default(); store.SaveTemplate(template);
            var batch = new BatchService().Create([new(item, 1)], template, Date);
            store.SaveHistory(batch, "Prévia", "teste");
            template.Name = "Changed"; store.SaveTemplate(template);
            Assert.NotEqual("Changed", Assert.Single(store.History()).Batch.Template.Name);
            store.Backup(Path.Combine(directory, "backup.db"));
            Assert.Single(new SqliteStore(Path.Combine(directory, "backup.db")).Search("", null));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }

    [Fact] public void SubDescriptionTokenIsValidAndOptional()
    {
        var template = PlateTemplate.Default();
        template.Elements[1].Text = "{descricao} {subdescricao}";
        PlateRules.ValidateTemplate(template);
        var filled = Item() with { Description = "ARROZ", SubDescription = "Tipo 1 - 5kg" };
        Assert.Equal("ARROZ Tipo 1 - 5kg", PlateRules.Resolve("{descricao} {subdescricao}", filled));
        Assert.Equal("ARROZ ", PlateRules.Resolve("{descricao} {subdescricao}", Item() with { Description = "ARROZ" }));
        Assert.NotNull(new BatchService().Create([new(Item(), 1)], template, Date));
    }

    [Fact] public void SubDescriptionIsSavedAndOldItemsLoadWithoutIt()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.SaveItem(Item() with { Id = "manual:sub", SubDescription = "Pacote 5kg" });
            Assert.Equal("Pacote 5kg", Assert.Single(store.Search("", null)).SubDescription);
            var old = System.Text.Json.JsonSerializer.Deserialize<PriceItem>(
                System.Text.Json.JsonSerializer.Serialize(Item() with { Family = "X" })
                    .Replace(",\"SubDescription\":null", ""))!;
            Assert.Null(old.SubDescription);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ReimportKeepsManualSubDescription()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.Import(new ImportBatch("h1", "a.xlsx", [Item() with { Id = "x" }], []));
            store.SaveItem(Item() with { Id = "x", SubDescription = "Pacote 5kg" });
            store.Import(new ImportBatch("h2", "b.xlsx", [Item() with { Id = "x", Price = 6.99m }], []));
            var saved = Assert.Single(store.Search("", null));
            Assert.Equal(6.99m, saved.Price);
            Assert.Equal("Pacote 5kg", saved.SubDescription);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ManualProductFamilyGroupAndSubDescriptionOverridesSurviveReimport()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var original = Item() with
            {
                Id = "offer:old", Source = SourceKind.Promotion, Family = "12", GroupCode = "99",
                Description = "Descrição importada", SubDescription = "Subdescrição importada",
                GroupDescription = "Grupo importado", Quantity = 2
            };
            store.Import(new ImportBatch("first", "primeira.xlsx", [original], [],
                [new FamilyInfo("12", "Família importada")]));

            var edited = original with
            {
                Description = "Descrição manual", Family = "13", SubDescription = "Subdescrição manual"
            };
            store.SaveItem(edited);
            store.SaveFamily(new FamilyInfo("13", "Família manual"));
            store.SaveGroupDescription("99", "Grupo manual");

            var reimported = original with
            {
                Id = "offer:new", Description = "Descrição nova da planilha",
                Family = "88", SubDescription = null, GroupDescription = "Grupo novo da planilha"
            };
            store.Import(new ImportBatch("second", "segunda.xlsx", [reimported], [],
                [new FamilyInfo("88", "Família nova da planilha"), new FamilyInfo("13", "Família alterada pela planilha")]));

            var saved = Assert.Single(store.Search("", SourceKind.Promotion), x => x.Id == "offer:new");
            Assert.Equal("Descrição manual", saved.Description);
            Assert.Equal("13", saved.Family);
            Assert.Equal("Família manual", saved.FamilyDescription);
            Assert.Equal("Subdescrição manual", saved.SubDescription);
            Assert.Equal("Grupo manual", saved.GroupDescription);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void DeletingLastOfferRetainsProductAndReimportReusesManualDetails()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var offer = Item() with
            {
                Id = "offer:old", Description = "Produto importado", Family = "12",
                SubDescription = "Subdescrição original"
            };
            store.Import(new ImportBatch("offer", "oferta.xlsx", [offer], [],
                [new FamilyInfo("12", "Bebidas")]));
            store.SaveItem(offer with
            {
                Description = "Produto editado",
                Family = "12",
                SubDescription = "Subdescrição editada"
            });

            Assert.Equal(1, store.DeleteItems([offer.Id]));
            var retained = Assert.Single(store.Search("", null));
            Assert.Equal("product:1", retained.Id);
            Assert.Equal(SourceKind.Catalog, retained.Source);
            Assert.Equal(0m, retained.Price);
            Assert.Equal("Produto editado", retained.Description);
            Assert.Equal("Bebidas", retained.FamilyDescription);
            Assert.Equal("Subdescrição editada", retained.SubDescription);

            store.Import(new ImportBatch("offer-again", "oferta-atualizada.xlsx",
                [offer with { Id = "offer:new", Description = "Descrição da nova oferta", SubDescription = null }], []));
            var restoredOffer = Assert.Single(store.Search("", SourceKind.Offer));
            Assert.Equal("Produto editado", restoredOffer.Description);
            Assert.Equal("Subdescrição editada", restoredOffer.SubDescription);
            Assert.Empty(store.Search("", SourceKind.Catalog));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void DeletingImportedOrExpiredConditionsRetainsCatalogProduct()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var importedStore = new SqliteStore(Path.Combine(dir, "imports.db"));
            var imported = Item() with { Id = "offer:import", Description = "Produto da oferta" };
            importedStore.Import(new ImportBatch("import-hash", "oferta.xlsx", [imported], []));
            Assert.Equal(1, importedStore.DeleteImport("import-hash"));
            var importedProduct = Assert.Single(importedStore.Search("", null));
            Assert.Equal(SourceKind.Catalog, importedProduct.Source);
            Assert.Equal("Produto da oferta", importedProduct.Description);

            var expiredStore = new SqliteStore(Path.Combine(dir, "expired.db"));
            var expired = Item() with { Id = "promotion:expired", Source = SourceKind.Promotion,
                End = new DateOnly(2026, 1, 1), Quantity = 2 };
            expiredStore.Import(new ImportBatch("expired-hash", "promocao.xlsx", [expired], []));
            Assert.Equal(1, expiredStore.DeleteExpired(new DateOnly(2026, 10, 20)));
            var expiredProduct = Assert.Single(expiredStore.Search("", null));
            Assert.Equal(SourceKind.Catalog, expiredProduct.Source);
            Assert.Equal("Produto teste", expiredProduct.Description);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void DefaultTemplateIncludesOptionalSubDescription()
    {
        var template = PlateTemplate.Default();
        PlateRules.ValidateTemplate(template);
        var element = Assert.Single(template.Elements, x => x.Text == "{subdescricao}");
        Assert.Equal("Tipo 1", PlateRules.Resolve(element.Text, Item() with { SubDescription = "Tipo 1" }));
        Assert.Equal("", PlateRules.Resolve(element.Text, Item()));
        Assert.NotNull(new BatchService().Create([new(Item(), 1)], template, Date));
    }

    [Fact] public void ExpiredCleanupRemovesEmptiedImportsAndAllowsReimport()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var batch = new ImportBatch("offer-hash", "oferta.xlsx", [Item() with { Id = "exp", End = new DateOnly(2026, 3, 1) }], []);
            Assert.True(store.Import(batch));
            Assert.Equal(1, store.DeleteExpired(new DateOnly(2026, 10, 20)));
            Assert.Empty(store.ListImports());
            Assert.True(store.Import(batch));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void DeletingLastItemRemovesImportRecord()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.Import(new ImportBatch("two-items", "duas.xlsx", [Item() with { Id = "a" }, Item() with { Id = "b" }], []));
            store.DeleteItem("a");
            Assert.Equal(1, Assert.Single(store.ListImports()).LinkedItems);
            store.DeleteItem("b");
            Assert.Empty(store.ListImports());
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ImportWithoutLinksCanBeRemovedWithoutTouchingProducts()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "test.db");
            var store = new SqliteStore(path);
            store.SaveItem(Item() with { Id = "manual:x" });
            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "INSERT INTO imports VALUES('legacy','antigo.xls','2026-01-01T00:00:00+00:00')";
                command.ExecuteNonQuery();
            }
            Assert.False(Assert.Single(store.ListImports()).Managed);
            Assert.Equal(0, store.DeleteImport("legacy"));
            Assert.Empty(store.ListImports());
            Assert.Single(store.Search("", null));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ImporterReadsFamilyCodeAndDescriptionFromSeparateColumn()
    {
        object?[][] rows = [
            ["Produto", "Descrição", "Preço Venda", "Família", "Descrição Família"],
            ["1", "Iogurte morango", 3.5, "012", "LATICÍNIOS"],
            ["2", "Iogurte uva", 3.5, "012", "LATICÍNIOS"]
        ];
        var batch = VrImporter.ParseRows(rows, "test.xlsx", "Sheet0", "a")!;
        Assert.Empty(batch.Issues);
        Assert.All(batch.Items, x => Assert.Equal("012", x.Family));
        var family = Assert.Single(batch.Families!);
        Assert.Equal("LATICÍNIOS", family.Description);
    }

    [Fact] public void ImporterSplitsFamilyCodeAndDescriptionFromSingleCell()
    {
        object?[][] rows = [
            ["Produto", "Descrição", "Preço Venda", "Família"],
            ["1", "Suco", 4, "12 - BEBIDAS"]
        ];
        var batch = VrImporter.ParseRows(rows, "test.xlsx", "Sheet0", "a")!;
        Assert.Equal("12", Assert.Single(batch.Items).Family);
        Assert.Equal("BEBIDAS", Assert.Single(batch.Families!).Description);
    }

    [Fact] public void FamilyDescriptionIsStoredOnceAndResolvedOnSearch()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.Import(new ImportBatch("h", "a.xlsx",
                [Item() with { Id = "c", Source = SourceKind.Catalog, End = null, Family = "012" }], [],
                [new FamilyInfo("012", "LATICÍNIOS")]));
            Assert.Equal("LATICÍNIOS", Assert.Single(store.Search("", null)).FamilyDescription);
            store.SaveFamily(new FamilyInfo("12", "LATICÍNIOS PREMIUM"));
            Assert.Equal("LATICÍNIOS PREMIUM", Assert.Single(store.Search("", null)).FamilyDescription);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void FamilyPlateUsesFamilyDescriptionAndRequiresSameCondition()
    {
        var a = Item() with { Id = "a", Code = "1", Family = "012", FamilyDescription = "LATICÍNIOS" };
        var b = a with { Id = "b", Code = "2", Description = "Outro produto" };
        var plate = FamilyPlates.Build([a, b]);
        Assert.Equal("LATICÍNIOS", plate.Description);
        Assert.Equal("familia:12", plate.Code);
        Assert.NotNull(new BatchService().Create([new(plate, 1)], PlateTemplate.Default(), Date));
        Assert.Equal("LATICÍNIOS", PlateRules.Resolve("{descricao_familia}", a));

        Assert.Throws<InvalidOperationException>(() => FamilyPlates.Build([a, b with { Price = 9.99m }]));
        Assert.Throws<InvalidOperationException>(() => FamilyPlates.Build([a with { FamilyDescription = null }]));
        Assert.Throws<InvalidOperationException>(() => FamilyPlates.Build([a, b with { Family = "99" }]));
    }

    [Fact] public void ParserKeepsPromotionGroupDescription()
    {
        object?[][] rows = [
            ["Código", "Descrição", "Data Início", "Data Término", "Valor Final", "Quantidade"],
            ["024803", "SORVETE KIBON MINI 92G", "30/09/2026 - QUA", "31/12/2026 - QUI", "", 2],
            ["", "051210 - SORV KIBON MINI CHICABON CHOC 92G", "", "", 10d, ""]
        ];
        var batch = VrImporter.ParseRows(rows, "test.xlsx", "Sheet0", "a")!;
        Assert.Equal("SORVETE KIBON MINI 92G", Assert.Single(batch.Items).GroupDescription);
    }

    [Fact] public void PromotionGroupDescriptionIsUsedWhenProductHasNoFamily()
    {
        var a = Item() with { Id = "a", Code = "1", Source = SourceKind.Promotion, GroupCode = "24803",
            GroupDescription = "SORVETE KIBON MINI 92G", Quantity = 2, Rule = QuantityRule.UnitPrice };
        var b = a with { Id = "b", Code = "2" };
        var plate = FamilyPlates.Build([a, b]);
        Assert.Equal("SORVETE KIBON MINI 92G", plate.Description);
        Assert.Equal("grupo:24803", plate.Code);
        // Com família descrita, a família tem prioridade sobre o grupo.
        var withFamily = a with { Family = "012", FamilyDescription = "SORVETES" };
        Assert.Equal("SORVETES", FamilyPlates.Build([withFamily]).Description);
        // Sem família e fora de grupo de promoção, não há como montar a placa coletiva.
        Assert.Null(FamilyPlates.Key(Item()));
    }

    [Fact] public void GroupPlateUsesPromotionGroupEvenWhenProductHasFamily()
    {
        var a = Item() with { Id = "a", Code = "1", Source = SourceKind.Promotion, GroupCode = "024803",
            GroupDescription = "SORVETES", Family = "12", FamilyDescription = "CONGELADOS", Quantity = 2 };
        var b = a with { Id = "b", Code = "2", Description = "Outro produto" };

        var plate = GroupPlates.Build([a, b]);

        Assert.Equal("grupo:24803", plate.Code);
        Assert.Equal("Grupo 24803", plate.DisplayCode);
        Assert.Equal("SORVETES", plate.Description);
        Assert.Null(plate.Family);
        Assert.Equal("SORVETES", plate.FamilyDescription);
        Assert.Throws<InvalidOperationException>(() => GroupPlates.Build([a, b with { GroupCode = "99" }]));
        Assert.Throws<InvalidOperationException>(() => GroupPlates.Build([a, b with { Price = 9.99m }]));
        Assert.Throws<InvalidOperationException>(() => GroupPlates.Build([a with { GroupDescription = null }]));
    }

    [Fact] public void SaveGroupDescriptionUpdatesEveryPromotionInThatGroup()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var first = Item() with { Id = "p1", Code = "1", Source = SourceKind.Promotion,
                GroupCode = "012", GroupDescription = "ANTES", Quantity = 2 };
            var second = first with { Id = "p2", Code = "2", GroupCode = "12" };
            var other = first with { Id = "p3", Code = "3", GroupCode = "99", GroupDescription = "OUTRO" };
            store.Import(new ImportBatch("groups", "promo.xlsx", [first, second, other], []));

            store.SaveGroupDescription("00012", "DEPOIS");

            Assert.All(store.Search("", SourceKind.Promotion).Where(x => x.GroupCode != "99"),
                x => Assert.Equal("DEPOIS", x.GroupDescription));
            Assert.Equal("OUTRO", store.Search("", SourceKind.Promotion).Single(x => x.GroupCode == "99").GroupDescription);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ReimportingSameFileFillsMissingGroupDescription()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var promotion = Item() with { Id = "p1", Source = SourceKind.Promotion, GroupCode = "1", Quantity = 2, Rule = QuantityRule.UnitPrice };
            Assert.True(store.Import(new ImportBatch("hp", "promo.xlsx", [promotion], [])));
            Assert.False(store.Import(new ImportBatch("hp", "promo.xlsx", [promotion with { GroupDescription = "BEBIDA MISTA" }], [])));
            Assert.Equal("BEBIDA MISTA", Assert.Single(store.Search("", null)).GroupDescription);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void EachMarginIsAppliedIndependently()
    {
        var plate = PlateTemplate.Default(); // 95 x 135 mm
        Assert.Equal((2, 2), Pagination.Grid(210, 297, new PageMargins(7, 7, 7, 7), 3, plate));
        // Só a inferior grande: perde uma linha, mantém as colunas.
        Assert.Equal((2, 1), Pagination.Grid(210, 297, new PageMargins(7, 7, 40, 7), 3, plate));
        // Só a esquerda grande: perde uma coluna, mantém as linhas.
        Assert.Equal((1, 2), Pagination.Grid(210, 297, new PageMargins(7, 7, 7, 30), 3, plate));
        // Superior e inferior somam; esquerda e direita não interferem na altura.
        Assert.Equal((2, 1), Pagination.Grid(210, 297, new PageMargins(25, 7, 25, 7), 3, plate));
    }

    [Fact] public void SingleMarginOverloadMatchesFourEqualMargins()
        => Assert.Equal(
            Pagination.Grid(210, 297, 7, 3, PlateTemplate.Default()),
            Pagination.Grid(210, 297, PageMargins.All(7), 3, PlateTemplate.Default()));

    [Fact] public void NonFiniteIndividualMarginIsRejected()
        => Assert.Throws<InvalidOperationException>(() =>
            Pagination.Grid(210, 297, new PageMargins(7, double.NaN, 7, 7), 3, PlateTemplate.Default()));

    [Fact] public void ProductImageIsLinkedByCodeAndResolvedOnSearch()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.SaveItem(Item() with { Id = "manual:img" });
            var imageId = store.AddImage("foto", "hash-1", [1, 2, 3], [4, 5]);
            // Arquivo idêntico (mesmo hash) não duplica a imagem.
            Assert.Equal(imageId, store.AddImage("outro nome", "hash-1", [9], [9]));
            Assert.Equal(imageId, store.FindImage("hash-1"));
            Assert.Null(Assert.Single(store.Search("", null)).ImageId);

            store.SetProductImage("000001", imageId); // aceita o código com zeros à esquerda
            Assert.Equal(imageId, Assert.Single(store.Search("", null)).ImageId);
            var info = Assert.Single(store.Images());
            Assert.Equal("foto", info.Name); Assert.Equal(1, info.ProductCount); Assert.Equal(0, info.LayoutCount);
            Assert.Equal(new byte[] { 1, 2, 3 }, store.GetImage(imageId));

            store.SetProductImage("1", null);
            Assert.Null(Assert.Single(store.Search("", null)).ImageId);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ProductImageIsNotStoredInsideTheItem()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.SaveItem(Item() with { ImageId = "fantasma" });
            Assert.Null(Assert.Single(store.Search("", null)).ImageId);
            Assert.Throws<InvalidOperationException>(() => store.SetProductImage("1", "inexistente"));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ImageUsedByLayoutCannotBeDeleted()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var logo = store.AddImage("logo", "hash-logo", [1], [1]);
            store.SetProductImage("1", logo);
            var template = PlateTemplate.Default();
            template.Elements.Add(new() { IsImage = true, Text = "", ImageId = logo, X = 0, Y = 0, Width = 10, Height = 10 });
            PlateRules.ValidateTemplate(template);
            store.SaveTemplate(template);
            Assert.Equal(1, Assert.Single(store.Images()).LayoutCount);
            Assert.Throws<InvalidOperationException>(() => store.DeleteImage(logo));

            template.Elements.RemoveAt(template.Elements.Count - 1);
            store.SaveTemplate(template);
            Assert.Equal(1, store.DeleteImage(logo)); // 1 vínculo de produto removido
            Assert.Empty(store.Images());
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void ImageElementsSkipTextValidationAndSurviveSnapshot()
    {
        var template = PlateTemplate.Default();
        template.Elements.Add(new() { IsImage = true, Text = "{inexistente}", ImageId = "abc", X = 0, Y = 0, Width = 10, Height = 10 });
        PlateRules.ValidateTemplate(template); // o texto de um elemento de imagem é ignorado
        var batch = new BatchService().Create([new(Item(), 1)], template, Date);
        var copy = batch.Template.Elements[^1];
        Assert.True(copy.IsImage); Assert.Equal("abc", copy.ImageId);
    }

    [Fact] public void DocumentRendersFixedAndCatalogImages() => RunOnSta(VerifyDocumentRendersFixedAndCatalogImages);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DocumentUsesBatchFieldsOnAllPagesAndChecksMinimumFontSize(bool spreadsheet) => RunOnSta(() =>
    {
        var template = new PlateTemplate
        {
            Elements = [
                new() { Text = "{titulo_oferta}", Width = 80, Height = 10, FontSize = 48, MinFontSize = 9 },
                new() { Text = "{data_impressao} {hora_impressao}", Width = 80, Height = 10, FontSize = 12, Y = 55 },
                new() { Text = "{data_impressao} {hora_impressao}", Width = 80, Height = 10, FontSize = 12, Y = 70,
                    Bold = false, TextStyles = [new() { Start = 0, Length = 16, Bold = true }] }
            ]
        };
        var service = new BatchService();
        var batch = spreadsheet
            ? service.CreateSpreadsheet([new(1, new Dictionary<string, string>(), 5, [])], template, Date, offerTitle: "Feira")
            : service.Create([new(Item(), 5)], template, Date, offerTitle: "Feira");
        batch = batch.ForSubmission(new DateTimeOffset(2027, 2, 3, 4, 5, 0, TimeSpan.FromHours(-3)));
        var renderer = new PlateRenderer();
        var document = renderer.Document(batch, 210, 297, 0, 0, false);
        Assert.Equal(2, document.Pages.Count);
        var plates = document.Pages.SelectMany(page => page.Child.Children.OfType<Canvas>()).ToList();
        Assert.Equal(5, plates.Count);
        foreach (var plate in plates)
        {
            var texts = plate.Children.OfType<Border>().Select(box => Assert.IsType<TextBlock>(box.Child)).ToList();
            Assert.Equal("Feira", texts[0].Text);
            Assert.InRange(texts[0].FontSize, 9, 47);
            Assert.Equal("03/02/2027 04:05", texts[1].Text);
            var runs = texts[2].Inlines.OfType<System.Windows.Documents.Run>().ToList();
            Assert.Equal("03/02/2027 04:05", string.Concat(runs.Select(run => run.Text)));
            Assert.Equal(System.Windows.FontWeights.Bold, Assert.Single(runs, run => run.Text == "03/02/2027").FontWeight);
            Assert.Equal(System.Windows.FontWeights.Normal, Assert.Single(runs, run => run.Text == "04:05").FontWeight);
            texts[2].Measure(new System.Windows.Size(texts[2].Width, double.PositiveInfinity));
            Assert.True(texts[2].DesiredSize.Height > 0);
        }
        var blank = batch with { OfferTitle = null };
        Assert.Null(renderer.Element(batch.Template.Elements[0], Assert.Single(blank.Plates()).Data));
        batch.Template.Elements[0].Height = 1;
        var error = Assert.Throws<InvalidOperationException>(() => renderer.Document(batch, 210, 297, 0, 0, false));
        Assert.Contains("não cabe", error.Message);
    });

    private static void RunOnSta(Action verify)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { verify(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void VerifyDocumentRendersFixedAndCatalogImages()
    {
        var imageBytes = CreateTestImage();
        var loadedImages = new List<string>();
        var renderer = new PlateRenderer
        {
            ImageLoader = id => { loadedImages.Add(id); return imageBytes; }
        };
        var template = PlateTemplate.Default();
        template.Elements.Add(new() { IsImage = true, ImageId = "layout-image", Width = 20, Height = 20 });
        template.Elements.Add(new() { IsImage = true, ImageId = ImageSources.Product, Width = 20, Height = 20 });
        template.Elements.Add(new() { IsImage = true, ImageId = ImageSources.Family, Width = 20, Height = 20 });
        var item = Item() with { ImageId = "product-image", FamilyImageId = "family-image" };
        var batch = new BatchService().Create([new(item, 1)], template, Date);

        var document = renderer.Document(batch, 210, 297, 0, 0, false);
        var page = Assert.IsType<System.Windows.Documents.FixedPage>(document.Pages[0].Child);
        var plate = Assert.IsType<Canvas>(page.Children[0]);
        var imageCount = plate.Children.OfType<Border>().Count(x => x.Child is System.Windows.Controls.Image);

        Assert.Equal(3, imageCount);
        Assert.Contains("layout-image", loadedImages);
        Assert.Contains("product-image", loadedImages);
        Assert.Contains("family-image", loadedImages);
    }

    private static byte[] CreateTestImage()
    {
        var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 0, 255 }, 4);
        bitmap.Freeze();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    [Fact] public void ImageElementDoesNotSatisfyConditionFieldRequirement()
    {
        var template = PlateTemplate.Default();
        template.Elements.RemoveAll(x => x.Text.Contains("{condicao}"));
        template.Elements.Add(new() { IsImage = true, Text = "{condicao}", X = 0, Y = 0, Width = 10, Height = 10 });
        Assert.Throws<InvalidOperationException>(() =>
            new BatchService().Create([new(Item() with { Quantity = 2, Rule = QuantityRule.BundleTotal }, 1)], template, Date));
    }

    [Fact] public void OldTemplateWithoutImageFieldsStillLoads()
    {
        var json = """{"SchemaVersion":1,"Name":"Antigo","WidthMm":95,"HeightMm":135,"Background":"#FFF03B","Elements":[{"Text":"{descricao}","X":5,"Y":30,"Width":90,"Height":30,"FontSize":24,"MinFontSize":9,"Foreground":"#111827","Background":"#00FFFFFF","Bold":true}]}""";
        var template = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(json)!;
        Assert.False(template.Elements[0].IsImage);
        Assert.Equal("", template.Elements[0].ImageId);
        PlateRules.ValidateTemplate(template);
    }

    [Fact] public void FamilyPlateDoesNotInheritAProductImage()
    {
        var a = Item() with { Id = "a", Family = "012", FamilyDescription = "LATICÍNIOS", ImageId = "foto-do-produto" };
        Assert.Null(FamilyPlates.Build([a]).ImageId);
    }

    [Fact] public void DeleteItemsRemovesSeveralItemsAtOnceAndCleansEmptiedImports()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.Import(new ImportBatch("h", "a.xlsx",
                [Item() with { Id = "a" }, Item() with { Id = "b" }, Item() with { Id = "c" }], []));
            Assert.Equal(2, store.DeleteItems(["a", "b", "a"])); // id repetido conta uma vez
            Assert.Equal("c", Assert.Single(store.Search("", null)).Id);
            Assert.Equal(1, Assert.Single(store.ListImports()).LinkedItems);
            Assert.Equal(0, store.DeleteItems(["inexistente"]));
            Assert.Equal(1, store.DeleteItems(["c"]));
            Assert.Empty(store.ListImports()); // importação esvaziada some da lista
            Assert.Equal("product:1", Assert.Single(store.Search("", null)).Id);
            Assert.Equal(0, store.DeleteItems([]));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void FamilyImageIsLinkedByFamilyCodeAndResolvedOnSearch()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            store.Import(new ImportBatch("h", "a.xlsx", [Item() with { Id = "c", Source = SourceKind.Catalog, End = null, Family = "012" }], []));
            var imageId = store.AddImage("familia", "hash-fam", [1], [1]);
            store.SetFamilyImage("12", imageId); // "12" e "012" são a mesma família
            var item = Assert.Single(store.Search("", null));
            Assert.Equal(imageId, item.FamilyImageId);
            Assert.Null(item.ImageId); // imagem de família não vira imagem do produto
            Assert.Equal(1, Assert.Single(store.Images()).FamilyCount);

            Assert.Equal(1, store.DeleteImage(imageId)); // remove o vínculo com a família
            Assert.Null(Assert.Single(store.Search("", null)).FamilyImageId);
            Assert.Throws<InvalidOperationException>(() => store.SetFamilyImage("12", "inexistente"));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void DynamicImageSourcesAreNotLibraryReferences()
    {
        Assert.True(ImageSources.IsDynamic(null));
        Assert.True(ImageSources.IsDynamic(""));
        Assert.True(ImageSources.IsDynamic(ImageSources.Family));
        Assert.True(ImageSources.IsDynamic(ImageSources.ProductOrFamily));
        Assert.False(ImageSources.IsDynamic("a1b2c3"));

        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var logo = store.AddImage("logo", "hash-logo", [1], [1]);
            var template = PlateTemplate.Default();
            foreach (var source in new[] { ImageSources.Product, ImageSources.Family, ImageSources.ProductOrFamily })
                template.Elements.Add(new() { IsImage = true, Text = "", ImageId = source, X = 0, Y = 0, Width = 10, Height = 10 });
            PlateRules.ValidateTemplate(template);
            store.SaveTemplate(template);
            Assert.Equal(0, Assert.Single(store.Images()).LayoutCount); // espaços dinâmicos não prendem a imagem
            Assert.Equal(0, store.DeleteImage(logo));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact] public void FamilyPlateCarriesFamilyImageButNotProductImage()
    {
        var a = Item() with { Id = "a", Family = "012", FamilyDescription = "LATICÍNIOS", ImageId = "foto-produto", FamilyImageId = "foto-familia" };
        var plate = FamilyPlates.Build([a]);
        Assert.Null(plate.ImageId);
        Assert.Equal("foto-familia", plate.FamilyImageId);
    }

    [Fact] public void ShortDateTokensDropTheYear()
    {
        var item = Item() with { Start = new DateOnly(2026, 10, 26), End = new DateOnly(2026, 11, 11) };
        Assert.Equal("26/10 ATÉ 11/11", PlateRules.Resolve("{inicio_curto} ATÉ {validade_curta}", item));
        Assert.Equal("", PlateRules.Resolve("{validade_curta}", Item() with { End = null }));
        var template = PlateTemplate.Default();
        template.Elements[1].Text = "OFERTA VÁLIDA DE {inicio_curto} ATÉ {validade_curta}";
        PlateRules.ValidateTemplate(template);
    }

    [Fact] public void FontFamilyDefaultsToSegoeUiAndOldTemplatesKeepIt()
    {
        Assert.All(PlateTemplate.Default().Elements, e => Assert.Equal("Segoe UI", e.FontFamily));
        var json = """{"SchemaVersion":1,"Name":"Antigo","WidthMm":95,"HeightMm":135,"Background":"#FFF03B","Elements":[{"Text":"{descricao}","X":5,"Y":30,"Width":90,"Height":30,"FontSize":24,"MinFontSize":9,"Foreground":"#111827","Background":"#00FFFFFF","Bold":true}]}""";
        Assert.Equal("Segoe UI", System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(json)!.Elements[0].FontFamily);
    }

    [Fact] public void TextAlignDefaultsToCenterAndOldTemplatesKeepIt()
    {
        Assert.All(PlateTemplate.Default().Elements, e => Assert.Equal("Center", e.TextAlign));
        var json = """{"SchemaVersion":1,"Name":"Antigo","WidthMm":95,"HeightMm":135,"Background":"#FFF03B","Elements":[{"Text":"{descricao}","X":5,"Y":30,"Width":90,"Height":30,"FontSize":24,"MinFontSize":9,"Foreground":"#111827","Background":"#00FFFFFF","Bold":true}]}""";
        var template = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(json)!;
        Assert.Equal("Center", template.Elements[0].TextAlign);
        template.Elements[0].TextAlign = "Left";
        var copy = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(System.Text.Json.JsonSerializer.Serialize(template))!;
        Assert.Equal("Left", copy.Elements[0].TextAlign); // o alinhamento sobrevive a salvar/duplicar/desfazer
        PlateRules.ValidateTemplate(copy);
    }

    [Fact] public void TextFormattingAppliesOnlyToSelectedCharactersAndMergesRuns()
    {
        var existing = new PlateTextStyle { Start = 1, Length = 3, Bold = true };
        var styles = PlateTextFormatting.Apply([existing], 5, 2, 3, style => style.Foreground = "#FF0000");

        Assert.Collection(styles,
            style => { Assert.Equal(1, style.Start); Assert.Equal(1, style.Length); Assert.True(style.Bold); },
            style => { Assert.Equal(2, style.Start); Assert.Equal(2, style.Length); Assert.True(style.Bold); Assert.Equal("#FF0000", style.Foreground); },
            style => { Assert.Equal(4, style.Start); Assert.Equal(1, style.Length); Assert.Equal("#FF0000", style.Foreground); });
    }

    [Fact] public void WholeElementFormattingClearsOnlyMatchingRunOverrides()
    {
        var styles = PlateTextFormatting.Clear(
            [new PlateTextStyle { Start = 0, Length = 3, FontFamily = "Arial", Bold = true }],
            style => style.FontFamily = null);

        var remaining = Assert.Single(styles);
        Assert.Null(remaining.FontFamily);
        Assert.True(remaining.Bold);
    }

    [Fact] public void TextFormattingTracksInsertedTextAndSurvivesTemplateSerialization()
    {
        var styles = PlateTextFormatting.Remap(
            [new PlateTextStyle { Start = 1, Length = 3, Italic = true }], "abcde", "abXcde");
        Assert.Equal(4, Assert.Single(styles).Length);

        var template = PlateTemplate.Default();
        template.Elements[0].Text = "Oferta {preco}";
        template.Elements[0].TextStyles = PlateTextFormatting.Apply([], template.Elements[0].Text.Length, 7, 7,
            style => { style.FontFamily = "Arial"; style.FontSize = 18; style.Underline = true; });
        var copy = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(
            System.Text.Json.JsonSerializer.Serialize(template))!;

        Assert.Equal("Arial", Assert.Single(copy.Elements[0].TextStyles).FontFamily);
        Assert.Equal(18, copy.Elements[0].TextStyles[0].FontSize);
        Assert.True(copy.Elements[0].TextStyles[0].Underline);
        PlateRules.ValidateTemplate(copy);
    }

    [Fact] public void RoundedRectangleKeepsCircularCornersAcrossAspectRatios()
    {
        foreach (var (width, height) in new[] { (90d, 15d), (15d, 90d), (35d, 25d), (12d, 12d) })
        {
            var (radiusX, radiusY) = PlateShapes.RoundedRectangleRadii(width, height);
            Assert.Equal(width * radiusX, height * radiusY, 10);
            Assert.True(radiusX > 0 && radiusX <= 0.2);
            Assert.True(radiusY > 0 && radiusY <= 0.2);
        }
    }

    [Fact] public void RoundedRectangleShapeIsValidatedAndPersisted()
    {
        Assert.True(PlateShapes.IsShape(PlateShapes.RoundedRectangle));
        var template = PlateTemplate.Default();
        template.Elements[0] = new PlateElement
        {
            Shape = PlateShapes.RoundedRectangle, Width = 25, Height = 12,
            Background = "#FFFF00", Foreground = "#111111", StrokeWidth = 0.8
        };

        PlateRules.ValidateTemplate(template);
        var copy = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(
            System.Text.Json.JsonSerializer.Serialize(template))!;

        Assert.Equal(PlateShapes.RoundedRectangle, copy.Elements[0].Shape);
        Assert.Equal(0.8, copy.Elements[0].StrokeWidth);
    }

    [Fact] public void ShapeElementsAreValidatedAndPersisted()
    {
        var template = PlateTemplate.Default();
        template.Elements[0] = new PlateElement
        {
            Shape = PlateShapes.Arrow, Width = 25, Height = 12, Background = "#FFFF00",
            Foreground = "#111111", StrokeWidth = 0.8
        };
        PlateRules.ValidateTemplate(template);

        var copy = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(
            System.Text.Json.JsonSerializer.Serialize(template))!;
        Assert.Equal(PlateShapes.Arrow, copy.Elements[0].Shape);
        Assert.Equal(0.8, copy.Elements[0].StrokeWidth);
    }

    [Fact] public void CustomFieldsAndLegacyJsonRemainCompatible()
    {
        var template = PlateTemplate.Default();
        template.CustomFields = ["lote"];
        template.Elements[0].Text = "{lote}";
        PlateRules.ValidateTemplate(template);

        var json = System.Text.Json.JsonSerializer.Serialize(template);
        Assert.Contains("\"CustomFields\"", json);
        var copy = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(json)!;
        Assert.Equal(["lote"], copy.CustomFields);

        var old = """
        {"SchemaVersion":1,"Id":"old","Name":"Antigo","WidthMm":95,"HeightMm":135,"Background":"#FFF03B","Elements":[]}
        """;
        var oldTemplate = System.Text.Json.JsonSerializer.Deserialize<PlateTemplate>(old)!;
        Assert.NotNull(oldTemplate.CustomFields);
        Assert.Empty(oldTemplate.CustomFields);
    }

    [Fact] public void SpreadsheetMappingFormatsAndRejectsInvalidRows()
    {
        var headers = new[] { "Descrição", "Preço", "Validade", "Cópias" };
        Assert.True(SpreadsheetMapper.SuggestColumn(headers, "descricao") is 0);

        var lines = new[]
        {
            new SpreadsheetLine(2, new object?[] { "Arroz", "R$ 1.234,50", "31/12/2026", "2" }),
            new SpreadsheetLine(3, new object?[] { "", "abc", "31-12-2026", "0" })
        };
        var mappings = new[]
        {
            new SpreadsheetMapping("descricao", 0, SpreadsheetFieldFormat.Text, true),
            new SpreadsheetMapping("preco", 1, SpreadsheetFieldFormat.Currency, true),
            new SpreadsheetMapping("validade", 2, SpreadsheetFieldFormat.Date, true)
        };
        var resolved = SpreadsheetMapper.Resolve(lines, mappings, 3);
        Assert.Contains(resolved[0].Values, x => x.Key == "preco" && x.Value.Contains("1.234"));
        Assert.Equal(2, resolved[0].Copies);
        Assert.Contains(resolved[1].Issues, x => x.Field == "descricao");
        Assert.Contains(resolved[1].Issues, x => x.Field == "Cópias");
    }

    [Fact] public void SpreadsheetMapperRecognizesEncarteHeadersAndWeekdayDates()
    {
        var headers = new[] { "Código", "Descrição", "Preço Oferta", "Preço Normal", "Data Início", "Data Término", "Família", "Descrição Família" };
        Assert.Equal(0, SpreadsheetMapper.SuggestColumn(headers, "codigo"));
        Assert.Equal(1, SpreadsheetMapper.SuggestColumn(headers, "descricao"));
        Assert.Equal(2, SpreadsheetMapper.SuggestColumn(headers, "preco"));
        Assert.Equal(3, SpreadsheetMapper.SuggestColumn(headers, "preco_normal"));
        Assert.Equal(4, SpreadsheetMapper.SuggestColumn(headers, "inicio"));
        Assert.Equal(5, SpreadsheetMapper.SuggestColumn(headers, "validade"));

        var mappings = new[]
        {
            new SpreadsheetMapping("descricao", 1, SpreadsheetFieldFormat.Text, true),
            new SpreadsheetMapping("preco", 2, SpreadsheetFieldFormat.Currency, true),
            new SpreadsheetMapping("inicio", 4, SpreadsheetFieldFormat.Date, true),
            new SpreadsheetMapping("validade", 5, SpreadsheetFieldFormat.Date, true)
        };
        var lines = new[] { new SpreadsheetLine(2, new object?[] { "21505", "ABS NATURALMENTE", "8.99", "11.49", "24/11/2026 - TER", "07/12/2026 - SEG", "", "" }) };
        var resolved = SpreadsheetMapper.Resolve(lines, mappings, null);
        Assert.Empty(Assert.Single(resolved).Issues);
        Assert.Equal("24/11/2026", resolved[0].Values["inicio"]);
        Assert.Equal("07/12/2026", resolved[0].Values["validade"]);
    }

    [Fact] public void SpreadsheetBatchLimitsCopiesAndDoesNotTouchStoreTables()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new SqliteStore(Path.Combine(dir, "test.db"));
            var before = CountBusinessRows(store);
            var template = PlateTemplate.Default();
            var row = new SpreadsheetPlateRow(2,
                new Dictionary<string, string> { ["descricao"] = "Produto", ["preco"] = "R$ 9,90" }, 1, []);
            var batch = new BatchService().CreateSpreadsheet([row], template, Date);
            store.SaveHistory(batch, "Envio iniciado", "2 placas");

            Assert.Equal("spreadsheet", batch.BatchType);
            Assert.Equal(before, CountBusinessRows(store));
            var json = System.Text.Json.JsonSerializer.Serialize(batch);
            Assert.Contains("\"descricao\"", json);
            Assert.DoesNotContain("nome-do-arquivo.xlsx", json);
            Assert.DoesNotContain("C:\\", json);
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

        [Fact] public void SpreadsheetAutoMappingUsesNormalizedSynonymsWithoutConfusingFields()
        {
            var headers = new[] { "PREÇO OFERTA", "Nome", "DATA DE TÉRMINO", "SKU" };
            var suggested = SpreadsheetMapper.SuggestMappings(headers, [], ["preco", "descricao", "validade", "codigo"]);
            Assert.Equal(0, suggested["preco"].ColumnIndex);
            Assert.Equal(1, suggested["descricao"].ColumnIndex);
            Assert.Equal(2, suggested["validade"].ColumnIndex);
            Assert.Equal(3, suggested["codigo"].ColumnIndex);

            var remembered = SpreadsheetMapper.SuggestMappings(["Minha coluna", "Nome"], [],
                ["preco", "descricao"], [new LayoutColumnPair("minhacoluna", "preco")]);
            Assert.Equal(0, remembered["preco"].ColumnIndex);
            Assert.Equal("Mapeamento lembrado", remembered["preco"].Reason);
            var reapplied = SpreadsheetMapper.SuggestMappings([" MINHA-COLUNA ", "Produto"], [],
                ["preco", "descricao"], [new LayoutColumnPair("minhacoluna", "preco")]);
            Assert.Equal(0, reapplied["preco"].ColumnIndex);
            Assert.Equal(1, reapplied["descricao"].ColumnIndex);
        }

        [Fact] public void SpreadsheetAutoMappingUsesHighConfidenceContentAndSkipsAmbiguousColumns()
        {
            var lines = new[]
            {
                new SpreadsheetLine(2, new object?[] { "R$ 9,90", "24/11/2026", "Produto com descrição longa A" }),
                new SpreadsheetLine(3, new object?[] { "R$ 10,90", "25/11/2026", "Produto com descrição longa B" }),
                new SpreadsheetLine(4, new object?[] { "R$ 11,90", "26/11/2026", "Produto com descrição longa C" })
            };
            var suggestions = SpreadsheetMapper.SuggestMappings(["Coluna A", "Coluna B", "Coluna C"], lines,
                ["preco", "validade", "descricao"]);
            Assert.Equal(0, suggestions["preco"].ColumnIndex);
            Assert.Equal(1, suggestions["validade"].ColumnIndex);
            Assert.Equal(2, suggestions["descricao"].ColumnIndex);

            var ambiguous = SpreadsheetMapper.SuggestMappings(["A", "B"], [
                new SpreadsheetLine(2, new object?[] { 1, 2 }),
                new SpreadsheetLine(3, new object?[] { 3, 4 }),
                new SpreadsheetLine(4, new object?[] { 5, 6 })
            ], ["preco", "descricao"]);
            Assert.Empty(ambiguous);
        }

        [Fact] public void SpreadsheetDetectsCurrencyDatesAndDoesNotInventCodeZeros()
        {
            Assert.Equal(SpreadsheetFieldFormat.Currency, SpreadsheetMapper.DetectFormat("preco", ["1.234,50", "R$ 9,90", 8.99d]));
            Assert.Equal(SpreadsheetFieldFormat.Date, SpreadsheetMapper.DetectFormat("validade", [new DateTime(2026, 12, 7), 46362d, "24/11/2026"]));
            Assert.Equal(SpreadsheetFieldFormat.Text, SpreadsheetMapper.DetectFormat("codigo", ["00123", 123d]));
            Assert.Equal("R$ 1.234,50", SpreadsheetMapper.FormatExample("preco", "1.234,50", SpreadsheetFieldFormat.Auto));
            Assert.Equal("07/12/2026", SpreadsheetMapper.FormatExample("validade", new DateTime(2026, 12, 7), SpreadsheetFieldFormat.Auto));
            Assert.Equal("07/12", SpreadsheetMapper.FormatExample("validade_curta", new DateTime(2026, 12, 7), SpreadsheetFieldFormat.Auto));
            Assert.True(SpreadsheetMapper.HasAmbiguousFormat("preco", ["1.234"]));

            var shortDateSuggestions = SpreadsheetMapper.SuggestMappings(["Data de início"], [],
                ["inicio", "inicio_curto"]);
            Assert.Equal(shortDateSuggestions["inicio"].ColumnIndex, shortDateSuggestions["inicio_curto"].ColumnIndex);
            var dates = SpreadsheetMapper.Resolve([new SpreadsheetLine(2, new object?[] { new DateTime(2026, 12, 7) })],
                [
                    new SpreadsheetMapping("inicio", 0, SpreadsheetFieldFormat.Auto, false),
                    new SpreadsheetMapping("inicio_curto", 0, SpreadsheetFieldFormat.Auto, false)
                ], null);
            Assert.Equal("07/12/2026", dates[0].Values["inicio"]);
            Assert.Equal("07/12", dates[0].Values["inicio_curto"]);

            var result = SpreadsheetMapper.Resolve([new SpreadsheetLine(2, new object?[] { 123d })],
                [new SpreadsheetMapping("codigo", 0, SpreadsheetFieldFormat.Auto, false)], null);
            Assert.Contains(Assert.Single(result).Issues, issue => issue.IsWarning && issue.Message.Contains("zeros à esquerda"));
        }

        [Fact] public void SpreadsheetResolveAppliesEmptyAndCopyPoliciesAndBatchLimits()
        {
            var lines = new[]
            {
                new SpreadsheetLine(2, new object?[] { "Arroz", "R$ 9,90", 1 }),
                new SpreadsheetLine(3, new object?[] { "", "R$ 8,90", 1 })
            };
            var mappings = new[]
            {
                new SpreadsheetMapping("descricao", 0, SpreadsheetFieldFormat.Auto, true),
                new SpreadsheetMapping("preco", 1, SpreadsheetFieldFormat.Auto, true)
            };
            var ignored = SpreadsheetMapper.ResolveLines(lines, mappings,
                new SpreadsheetResolveOptions(SpreadsheetCopiesMode.OneForAll, 1, null, EmptyFieldPolicy.IgnoreLine));
            Assert.Equal(1, ignored.ReadyPlates);
            Assert.Equal(1, ignored.IgnoredRows);
            Assert.False(ignored.Rows[1].Selected);

            var blanks = SpreadsheetMapper.ResolveLines(lines, mappings,
                new SpreadsheetResolveOptions(SpreadsheetCopiesMode.Fixed, 3, null, EmptyFieldPolicy.PrintBlank));
            Assert.Equal(6, blanks.ReadyPlates);
            Assert.All(blanks.Rows, row => Assert.True(row.Selected));

            var optionalEmpty = SpreadsheetMapper.ResolveLines([lines[1]],
                [new SpreadsheetMapping("descricao", 0, SpreadsheetFieldFormat.Text, false)],
                new SpreadsheetResolveOptions(SpreadsheetCopiesMode.OneForAll, 1, null, EmptyFieldPolicy.IgnoreLine));
            Assert.False(Assert.Single(optionalEmpty.Rows).Selected);
            var optionalBlank = SpreadsheetMapper.ResolveLines([lines[1]],
                [new SpreadsheetMapping("descricao", 0, SpreadsheetFieldFormat.Text, false)],
                new SpreadsheetResolveOptions(SpreadsheetCopiesMode.OneForAll, 1, null, EmptyFieldPolicy.PrintBlank));
            Assert.True(Assert.Single(optionalBlank.Rows).Selected);

            var tooMany = SpreadsheetMapper.ResolveLines(Enumerable.Range(0, 5)
                    .Select(index => new SpreadsheetLine(index + 2, new object?[] { "Produto", "9,90" })).ToList(),
                mappings,
                new SpreadsheetResolveOptions(SpreadsheetCopiesMode.Fixed, 500, null, EmptyFieldPolicy.PrintBlank));
            Assert.Equal(0, tooMany.ReadyPlates);
            Assert.Equal(5, tooMany.IgnoredRows);

            var invalidCopies = SpreadsheetMapper.ResolveLines(lines, mappings,
                new SpreadsheetResolveOptions(SpreadsheetCopiesMode.Fixed, 501, null, EmptyFieldPolicy.PrintBlank));
            Assert.All(invalidCopies.Rows, row => Assert.False(row.Selected));

            var overflow = SpreadsheetMapper.ResolveLines([lines[0]], mappings,
                new SpreadsheetResolveOptions(SpreadsheetCopiesMode.OneForAll, 1, null, EmptyFieldPolicy.IgnoreLine),
                row => [new SpreadsheetIssue(row.SourceRow, "descricao", "Texto não cabe no campo Nome do produto.")]);
            Assert.Equal(0, overflow.ReadyPlates);
            Assert.Equal(1, overflow.IgnoredRows);
            Assert.Equal(1, overflow.CutTexts);
            Assert.False(Assert.Single(overflow.Rows).Selected);
        }

        [Fact] public void RememberedSpreadsheetMapStoresOnlyColumnNamesAndIsDeletedWithLayout()
        {
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var databasePath = Path.Combine(directory, "test.db");
                var store = new SqliteStore(databasePath);
                var template = PlateTemplate.Default();
                store.SaveTemplate(template);
                store.SaveColumnMap(new LayoutColumnMap(template.Id,
                    [new LayoutColumnPair("Preço Oferta", "preco")], "Fixed", 2, "cópias", "IgnoreLine"));

                var remembered = Assert.IsType<LayoutColumnMap>(store.ColumnMap(template.Id));
                Assert.Equal("precooferta", Assert.Single(remembered.Columns).Column);
                Assert.Equal("preco", remembered.Columns[0].Field);

                using var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={databasePath}");
                db.Open();
                using var read = db.CreateCommand();
                read.CommandText = "SELECT json FROM layout_column_maps WHERE layout_id=$id";
                read.Parameters.AddWithValue("$id", template.Id);
                var json = (string)read.ExecuteScalar()!;
                Assert.Contains("precooferta", json);
                Assert.DoesNotContain("ValorUnicoDaPlanilha", json);
                Assert.DoesNotContain("caminho-do-arquivo", json);

                store.DeleteTemplate(template.Id);
                Assert.Null(store.ColumnMap(template.Id));
            }
            finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
        }

    [Fact] public void TextFitRulesDetectOverflowAndLegacyHistoryDeserializes()
    {
        var element = new PlateElement
        {
            Width = 20,
            Height = 5,
            MinFontSize = 9,
            FontSize = 24,
            Text = "{descricao}"
        };
        Assert.False(PlateRules.TextFitsInElement(element, new string('W', 200)));
        Assert.True(PlateRules.TextFitsInElement(element, "OK"));

        var oldJson = """
        {"Id":"old","CreatedAt":"2026-10-19T10:00:00-03:00","SaleDate":"2026-10-19","Template":{"SchemaVersion":1,"Id":"t","Name":"Antigo","WidthMm":95,"HeightMm":135,"Background":"#FFF03B","Elements":[]},"Items":[]}
        """;
        var old = System.Text.Json.JsonSerializer.Deserialize<PrintBatch>(oldJson)!;
        Assert.Equal("catalog", old.BatchType);
        Assert.Null(old.ResolvedItems);
        Assert.Null(old.OfferTitle);
    }

    [Fact] public void CsvReaderRenamesHeadersAndSkipsEmptyRows()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "dados.csv");
        File.WriteAllText(path, "\nDescrição,Preço,Preço\nArroz,\"R$ 1.234,50\",9,90\n,\n");
        try
        {
            var data = new SpreadsheetReader().ReadCsv(path);
            Assert.Equal("Descrição", data.Headers[0]);
            Assert.Equal("Preço", data.Headers[1]);
            Assert.Equal("Preço (2)", data.Headers[2]);
            Assert.All(data.Lines, line => Assert.False(line.Cells.All(x => string.IsNullOrWhiteSpace(SpreadsheetMapper.CellText(x)))));
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    private static int CountBusinessRows(SqliteStore store)
    {
        var imports = store.ListImports().Count;
        var items = store.Search("", null).Count;
        var families = store.SearchFamilies("", null).Count;
        return imports + items + families;
    }
}
