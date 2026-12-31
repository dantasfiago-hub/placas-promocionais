using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Printing;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using MahApps.Metro.Controls;
using Placas.Application;
using Placas.Domain;
using Placas.Infrastructure;
using Placas.Rendering;

namespace Placas.Desktop;

public static class IconButton
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.RegisterAttached("Icon", typeof(Geometry), typeof(IconButton),
            new PropertyMetadata(null, OnIconChanged));

    public static readonly DependencyProperty HasIconProperty =
        DependencyProperty.RegisterAttached("HasIcon", typeof(bool), typeof(IconButton),
            new PropertyMetadata(false));

    public static Geometry? GetIcon(DependencyObject element) => (Geometry?)element.GetValue(IconProperty);
    public static void SetIcon(DependencyObject element, Geometry geometry) => element.SetValue(IconProperty, geometry);
    public static void SetIconByKey(DependencyObject element, string key)
    {
        var geometry = System.Windows.Application.Current.TryFindResource("Icon" + key) as Geometry
            ?? throw new InvalidOperationException($"Ícone não encontrado: {key}");
        SetIcon(element, geometry);
    }
    public static bool GetHasIcon(DependencyObject element) => (bool)element.GetValue(HasIconProperty);
    private static void SetHasIcon(DependencyObject element, bool value) => element.SetValue(HasIconProperty, value);

    private static void OnIconChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
        => SetHasIcon(element, e.NewValue is Geometry);
}

public sealed class ProductRow(PriceItem item) : INotifyPropertyChanged
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    public PriceItem Item { get; } = item;
    private bool selected;
    public bool Selected { get => selected; set { selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public string Origin => Item.Source switch { SourceKind.Catalog => "Catálogo", SourceKind.Offer => "Oferta", _ => "Promoção" };

    public bool IsExpired => Item.End is { } end && end < DateOnly.FromDateTime(DateTime.Today);
    public bool IsFuture => Item.Start is { } start && start > DateOnly.FromDateTime(DateTime.Today);
    public string Level => IsExpired ? "expired"
        : Item.Price <= 0 ? "zero"
        : IsFuture ? "future" : "ok";
    public string Situation => Level switch
    {
        "expired" => "Vencida",
        "zero" => "Preço zerado",
        "future" => "Futura",
        _ => Item.Source == SourceKind.Catalog ? "" : "Vigente"
    };
    public string Condition
    {
        get
        {
            if (Item.Quantity <= 1) return "";
            var quantity = Item.Quantity.ToString("0.##", Pt);
            return Item.Rule switch
            {
                QuantityRule.BundleTotal => $"{quantity} un. pelo total",
                QuantityRule.UnitPrice => $"{quantity} un. • preço por unidade",
                QuantityRule.Pending => $"{quantity} un. • preço por unidade",
                _ => $"{quantity} un. • preço por unidade"
            };
        }
    }
    public bool HasImage => !string.IsNullOrWhiteSpace(Item.ImageId);
    public string ImageMark => HasImage ? "Produto" : !string.IsNullOrWhiteSpace(Item.FamilyImageId) ? "Família" : "";
    public string FamilyLabel => string.IsNullOrWhiteSpace(Item.Family) ? ""
        : string.IsNullOrWhiteSpace(Item.FamilyDescription) ? Item.Family! : $"{Item.Family} - {Item.FamilyDescription}";
    public string SectorLabel => string.IsNullOrWhiteSpace(Item.SectorName) ? "Sem setor" : Item.SectorName!;
    public bool HasSub => !string.IsNullOrWhiteSpace(Item.SubDescription);
    public string Details => string.Join("\n",
        $"Arquivo: {Item.FileName}",
        $"Aba: {Item.Sheet} • Linha: {Item.Row}",
        $"Início: {Item.Start?.ToString("dd/MM/yyyy") ?? "—"}",
        $"Término: {Item.End?.ToString("dd/MM/yyyy") ?? "—"}",
        $"Grupo: {(string.IsNullOrWhiteSpace(Item.GroupCode) ? "—" : string.IsNullOrWhiteSpace(Item.GroupDescription) ? Item.GroupCode : $"{Item.GroupCode} - {Item.GroupDescription}")}");
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed record ImageChoice(string Id, string Name);
public sealed record FontChoice(string Name, System.Windows.Media.FontFamily Family);
public sealed record SectorChoice(string Label, string? Id);
public sealed class ImageRow(ImageInfo info)
{
    private System.Windows.Media.ImageSource? thumbnail;
    public string Id { get; } = info.Id;
    public string Name { get; set; } = info.Name;
    public string Size { get; } = info.Bytes >= 1_048_576 ? $"{info.Bytes / 1_048_576d:0.0} MB" : $"{info.Bytes / 1024d:0} KB";
    public int Products { get; } = info.ProductCount;
    public int Layouts { get; } = info.LayoutCount;
    public int Families { get; } = info.FamilyCount;
    public System.Windows.Media.ImageSource? Thumbnail => thumbnail ??= MainWindow.ToBitmap(info.Thumbnail);
}
public sealed class ImportRow(ImportRecord record)
{
    public ImportRecord Record { get; } = record;
    public string Name => Record.Name;
    public DateTimeOffset? CreatedAt => DateTimeOffset.TryParse(Record.Created, CultureInfo.InvariantCulture,
        DateTimeStyles.RoundtripKind, out var created) ? created.ToLocalTime() : null;
    public int LinkedItems => Record.LinkedItems;
    public string Status => Record.Managed ? "Pode ser excluída" : "Sem itens (remove só o registro)";
}
public sealed class BatchRow(PriceItem item, int copies)
{
    public PriceItem Item { get; set; } = item;
    public int Copies { get; set; } = copies;
    public bool Print { get; set; } = true;
    public string Description => Item.Description;
}
public sealed class BatchDisplayRow(
    string description, int copies, int index, PriceItem? item = null, Action<int>? copiesChanged = null,
    string? sector = null, string? identity = null, bool print = true,
    Action<bool>? printChanged = null) : INotifyPropertyChanged
{
    private int copies = copies;
    private bool print = print;
    public bool Print
    {
        get => print;
        set
        {
            if (value == print) return;
            print = value;
            printChanged?.Invoke(value);
            PropertyChanged?.Invoke(this, new(nameof(Print)));
        }
    }
    public string Description { get; } = description;
    public int Copies
    {
        get => copies;
        set
        {
            if (value == copies) return;
            if (value is < 1 or > 500)
                throw new InvalidOperationException("Use de 1 a 500 cópias por placa.");
            copiesChanged?.Invoke(value);
            copies = value;
            PropertyChanged?.Invoke(this, new(nameof(Copies)));
        }
    }
    public int Index { get; } = index;
    public PriceItem? Item { get; } = item;
    public string Sector { get; } = sector ?? "Sem setor";
    public string Identity { get; } = identity ?? index.ToString(CultureInfo.InvariantCulture);
    public event PropertyChangedEventHandler? PropertyChanged;
}
public sealed class SpreadsheetGridRow(SpreadsheetResolvedLine resolved) : INotifyPropertyChanged
{
    private bool selected = resolved.Selected;
    private string? statusOverride;
    public SpreadsheetResolvedLine Resolved { get; } = resolved;
    public int SourceRow => Resolved.SourceRow;
    public int Copies => Resolved.Copies;
    public string Status => statusOverride ?? Resolved.Status;
    public bool IsValid => Resolved.IsValid && statusOverride is null;
    public string? StatusOverride
    {
        get => statusOverride;
        set
        {
            statusOverride = value;
            if (value is not null) Selected = false;
            PropertyChanged?.Invoke(this, new(nameof(Status)));
            PropertyChanged?.Invoke(this, new(nameof(IsValid)));
        }
    }
    public bool Selected
    {
        get => selected;
        set
        {
            selected = value && IsValid;
            PropertyChanged?.Invoke(this, new(nameof(Selected)));
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainWindow : MetroWindow
{
    private enum FamilyFilterKind { All, Family, Unassigned }
    private sealed record FamilyFilterOption(string Label, FamilyFilterKind Kind, string? FamilyLabel = null);
    private enum SectorFilterKind { All, Sector, Unassigned }
    private sealed record SectorFilterOption(string Label, SectorFilterKind Kind, string? SectorName = null);

    private readonly IStore store;
    private readonly BatchService batchService = new();
    private readonly PlateRenderer renderer = new();
    private readonly ObservableCollection<BatchRow> basket = [];
    private readonly ObservableCollection<BatchDisplayRow> spreadsheetRows = [];
    private readonly ObservableCollection<ProductRow> products = [];
    private List<ProductRow> allProducts = [];
    private bool loadingFilters;
    private bool loadingProductsPage;
    private bool hasMoreProducts;
    private int productSearchGeneration;
    private int productSearchOffset;
    private string productSearchText = "";
    private SourceKind? productSearchSource;
    private const int ProductPageSize = 100;
    private List<ImageChoice> imageChoices = [];
    private const string ImageFilter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff";
    private static readonly HashSet<string> ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"];
    private PlateTemplate? editing;
    private readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private CancellationTokenSource? importCancellation;
    private string importReport = "Nenhuma importação realizada nesta sessão.";
    private PrintBatch? currentBatch;
    private PrintBatch? spreadsheetBatch;
    private bool preserveBatchOrder;
    // Placas de planilha desmarcadas. A referência de Values se mantém quando as cópias mudam.
    private readonly HashSet<IReadOnlyDictionary<string, string>> unmarkedPlates = new(ReferenceEqualityComparer.Instance);
    private bool darkTheme;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public MainWindow(IStore store)
    {
        this.store = store;
        InitializeComponent();
        Tabs.SelectedIndex = 0;
        Loaded += (_, _) => UpdateResponsiveLayout(ActualWidth, ActualHeight);
        UpdateNavigationState();
        UpdateResponsiveLayout(ActualWidth, ActualHeight);
        FitToWorkArea();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        previewTimer.Tick += (_, _) => { previewTimer.Stop(); RebuildVisuals(); };
        InitDesigner();
        SaleDate.SelectedDate = DateTime.Today;
        BatchTemplateBox.SelectionChanged += (_, _) =>
        {
            ConfigureOfferTitle(OfferTitleBox, BatchFieldWarning, BatchTemplateBox.SelectedItem as PlateTemplate);
            InvalidatePreview();
        };
        OfferTitleBox.TextChanged += (_, _) => InvalidatePreview();
        BatchGrid.ItemsSource = spreadsheetRows;
        basket.CollectionChanged += (_, _) => { UpdateBatchCount(); RefreshBatchGrid(); };
        UpdateBatchCount();
        RefreshBatchGrid();
        DocumentPreview.CommandBindings.Add(new CommandBinding(ApplicationCommands.Print, (_, e) => { PrintClick(this, e); e.Handled = true; }));
        renderer.ImageLoader = store.GetImage;
        RefreshTemplates(); RefreshProducts(); RefreshHistory(); RefreshImports(); RefreshImages();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(new Action(FitToWorkArea));

    private void UpdateBatchCount()
    {
        var count = spreadsheetBatch?.ResolvedItems?.Sum(x => x.Copies) ?? basket.Sum(x => x.Copies);
        BatchCountText.Text = ActualWidth < 940
            ? count.ToString(CultureInfo.InvariantCulture)
            : $"{count} {(count == 1 ? "placa" : "placas")} no lote";
        BatchCountButton.ToolTip = $"{count} {(count == 1 ? "placa" : "placas")} no lote — abrir Lote e impressão";
    }
    private void RefreshBatchGrid()
    {
        if (spreadsheetBatch is null && !BatchTemplateBox.IsEnabled)
        {
            var templates = store.Templates();
            var previous = BatchTemplateBox.SelectedItem as PlateTemplate;
            BatchTemplateBox.ItemsSource = templates;
            BatchTemplateBox.SelectedItem = templates.FirstOrDefault(x => x.Id == previous?.Id) ?? templates.FirstOrDefault();
        }
        BatchTemplateBox.IsEnabled = spreadsheetBatch is null;
        BatchTemplateBox.ToolTip = spreadsheetBatch is null ? null : "O layout foi definido na criação em massa.";
        spreadsheetRows.Clear();
        if (spreadsheetBatch?.ResolvedItems is { } resolved)
        {
            for (var i = 0; i < resolved.Count; i++)
            {
                var rowIndex = i;
                var values = resolved[rowIndex].Values;
                var description = values.TryGetValue("descricao", out var desc) && !string.IsNullOrWhiteSpace(desc)
                    ? desc
                    : values.TryGetValue("description", out desc) && !string.IsNullOrWhiteSpace(desc)
                        ? desc
                        : values.FirstOrDefault(x => x.Value.Length > 0).Value;
                var identity = resolved[rowIndex].Key ?? $"index:{rowIndex}";
                spreadsheetRows.Add(new BatchDisplayRow(string.IsNullOrWhiteSpace(description) ? $"Placa {i + 1}" : description,
                    resolved[rowIndex].Copies, rowIndex, copiesChanged: copies => UpdateBatchCopies(identity, copies),
                    sector: resolved[rowIndex].SectorName, identity: identity,
                    print: !unmarkedPlates.Contains(resolved[rowIndex].Values),
                    printChanged: print =>
                    {
                        if (print) unmarkedPlates.Remove(values); else unmarkedPlates.Add(values);
                        PrintSelectionChanged();
                    }));
            }
        }
        else
        {
            var sectors = store.Sectors();
            var ordered = basket.Select((row, index) => (row, index)).ToList();
            if (!preserveBatchOrder)
                ordered = ordered
                    .OrderBy(x => SectorOrdering.Rank(x.row.Item.SectorName, sectors))
                    .ThenBy(x => x.row.Item.Description, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                var (row, rowIndex) = ordered[i];
                spreadsheetRows.Add(new BatchDisplayRow(row.Item.Description, row.Copies, rowIndex, row.Item,
                    copies => UpdateBatchCopies(row.Item.Id, copies), sector: row.Item.SectorName,
                    identity: row.Item.Id, print: row.Print,
                    printChanged: print => { row.Print = print; PrintSelectionChanged(); }));
            }
        }
        UpdateBatchCount();
        UpdatePrintHeader();
    }

    private void UpdatePrintHeader()
    {
        if (BatchGrid.Columns[0].Header is not CheckBox header) return;
        var marked = spreadsheetRows.Count(x => x.Print);
        header.IsChecked = marked == 0 ? false : marked == spreadsheetRows.Count ? true : null;
    }

    private void PrintSelectionChanged()
    {
        UpdatePrintHeader();
        InvalidatePreview();
        var plates = spreadsheetRows.Where(x => x.Print).Sum(x => x.Copies);
        Status.Text = $"{plates} de {spreadsheetRows.Sum(x => x.Copies)} placas marcadas para impressão.";
    }

    private void MarkAllPlatesClick(object sender, RoutedEventArgs e)
    {
        // Parcialmente marcado ou vazio: marca todas. Tudo marcado: desmarca todas.
        var mark = spreadsheetRows.Any(x => !x.Print);
        foreach (var row in spreadsheetRows) row.Print = mark;
        UpdatePrintHeader();
    }

    private void UpdateBatchCopies(string identity, int copies)
    {
        if (spreadsheetBatch?.ResolvedItems is { } resolved)
        {
            var updated = resolved.ToList();
            var index = Enumerable.Range(0, updated.Count).FirstOrDefault(position =>
                (updated[position].Key ?? $"index:{position}") == identity, -1);
            if (index < 0) throw new InvalidOperationException("A placa do lote não está mais disponível.");
            updated[index] = updated[index] with { Copies = copies };
            if (updated.Sum(x => x.Copies) > 2000)
                throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
            spreadsheetBatch = spreadsheetBatch with { ResolvedItems = updated };
        }
        else
        {
            var row = basket.FirstOrDefault(x => x.Item.Id == identity);
            if (row is null) throw new InvalidOperationException("A placa do lote não está mais disponível.");
            if (basket.Sum(x => x.Copies) - row.Copies + copies > 2000)
                throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
            row.Copies = copies;
        }

        UpdateBatchCount();
        InvalidatePreview();
        Status.Text = "Quantidade da placa atualizada.";
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            foreach (var row in BatchGrid.SelectedItems.OfType<BatchDisplayRow>().Where(x => x.Identity == identity).ToList())
                BatchGrid.SelectedItems.Remove(row);
        }));
    }

    private void BatchCountClick(object sender, RoutedEventArgs e) => Tabs.SelectedIndex = 2;

    private void NavigateTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tabIndex }
            && int.TryParse(tabIndex, CultureInfo.InvariantCulture, out var index)
            && index >= 0 && index < Tabs.Items.Count)
            Tabs.SelectedIndex = index;
    }

    private void TabsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return;
        UpdateNavigationState();
        if (IsLoaded) UpdateResponsiveLayout(ActualWidth, ActualHeight);
    }

    private void UpdateNavigationState()
    {
        Button[] navigationButtons =
        [
            ProductsNavButton, LayoutsNavButton, BatchNavButton,
            HistoryNavButton, ImportsNavButton, ImagesNavButton
        ];
        for (var index = 0; index < navigationButtons.Length; index++)
        {
            var selected = index == Tabs.SelectedIndex;
            navigationButtons[index].Foreground = (Brush)System.Windows.Application.Current.Resources[
                selected ? "SurfaceBrush" : "TextSecondaryBrush"];
            navigationButtons[index].BorderBrush = Brushes.Transparent;
            navigationButtons[index].BorderThickness = new Thickness(0);
            navigationButtons[index].Background = selected
                ? (Brush)System.Windows.Application.Current.Resources["AccentBrush"]
                : Brushes.Transparent;
            navigationButtons[index].FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void WindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsLoaded) UpdateResponsiveLayout(e.NewSize.Width, e.NewSize.Height);
    }

    private void UpdateResponsiveLayout(double width, double height)
    {
        var compactHeader = width < 940;
        var compactVertical = height < 560;
        MainHeaderGrid.Height = height < 500 ? 48 : 56;
        MainHeaderGrid.ColumnDefinitions[0].Width = new GridLength(compactHeader ? 48 : 220);
        MainHeaderGrid.ColumnDefinitions[2].Width = new GridLength(compactHeader ? 116 : 190);
        BrandTitle.Visibility = compactHeader ? Visibility.Collapsed : Visibility.Visible;
        HeaderBrandPanel.Margin = compactHeader
            ? new Thickness(10, 0, 0, 0)
            : new Thickness(20, 0, 0, 0);
        HeaderLogoBorder.Margin = compactHeader
            ? new Thickness(0)
            : new Thickness(0, 0, 10, 0);
        UpdateBatchCount();
        MainNavScroll.HorizontalScrollBarVisibility = compactHeader ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;

        var oneFilterColumn = width < 720;
        var fourFilterColumns = width >= 1100;
        ProductFilterGrid.ColumnDefinitions.Clear();
        ProductFilterGrid.RowDefinitions.Clear();
        if (fourFilterColumns)
        {
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ProductFilterGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            SetFilterPosition(ProductSearchFilter, 0, 0);
            SetFilterPosition(ProductSourceFilter, 0, 1);
            SetFilterPosition(ProductSituationFilter, 0, 2);
            SetFilterPosition(ProductFamilyFilter, 0, 3);
            SetFilterPosition(ProductSectorFilter, 0, 4);
            SetFilterPosition(SearchButton, 0, 5);
            Grid.SetColumnSpan(ProductSearchFilter, 1);
        }
        else if (oneFilterColumn)
        {
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var row = 0; row < 6; row++)
                ProductFilterGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            SetFilterPosition(ProductSearchFilter, 0, 0);
            SetFilterPosition(ProductSourceFilter, 1, 0);
            SetFilterPosition(ProductSituationFilter, 2, 0);
            SetFilterPosition(ProductFamilyFilter, 3, 0);
            SetFilterPosition(ProductSectorFilter, 4, 0);
            SetFilterPosition(SearchButton, 5, 0);
            Grid.SetColumnSpan(ProductSearchFilter, 1);
        }
        else
        {
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            ProductFilterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (var row = 0; row < 4; row++)
                ProductFilterGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            SetFilterPosition(ProductSearchFilter, 0, 0);
            Grid.SetColumnSpan(ProductSearchFilter, 2);
            SetFilterPosition(ProductSourceFilter, 1, 0);
            SetFilterPosition(ProductSituationFilter, 1, 1);
            SetFilterPosition(ProductFamilyFilter, 2, 0);
            SetFilterPosition(ProductSectorFilter, 2, 1);
            SetFilterPosition(SearchButton, 3, 0);
            Grid.SetColumnSpan(SearchButton, 2);
        }

        DesignerGrid.ColumnDefinitions[0].Width = new GridLength(width < 720 ? 48 : width < 940 ? 52 : 56);
        DesignerGrid.ColumnDefinitions[2].Width = new GridLength(width < 720 ? 190 : width < 940 ? 220 : 266);

        var compactBatch = width < 1100;
        BatchSettingsGrid.ColumnDefinitions.Clear();
        BatchSettingsGrid.RowDefinitions.Clear();
        if (compactBatch)
        {
            for (var column = 0; column < 3; column++)
                BatchSettingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            BatchSettingsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BatchSettingsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            SetBatchSettingPosition(BatchTemplateSetting, 0, 0);
            SetBatchSettingPosition(BatchPaperSetting, 0, 2);
            SetBatchSettingPosition(PageMarginsGroup, 1, 0);
            Grid.SetColumnSpan(PageMarginsGroup, 3);
        }
        else
        {
            BatchSettingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            BatchSettingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            BatchSettingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            BatchSettingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.2, GridUnitType.Star) });
            BatchSettingsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            SetBatchSettingPosition(BatchTemplateSetting, 0, 0);
            SetBatchSettingPosition(BatchPaperSetting, 0, 2);
            SetBatchSettingPosition(PageMarginsGroup, 0, 3);
            Grid.SetColumnSpan(PageMarginsGroup, 1);
        }

        var pageMargin = width < 720 ? 10 : width < 940 ? 16 : 24;
        ProductsGrid.MinHeight = compactVertical ? 60 : 100;
        if (Tabs.SelectedIndex is 0 or 1)
            if (Tabs.SelectedContent is FrameworkElement content && content is Border border
                && border.Child is DockPanel page)
                page.Margin = new Thickness(pageMargin, compactVertical ? 8 : width < 720 ? 10 : 16,
                    pageMargin, compactVertical ? 8 : width < 720 ? 10 : 16);
    }

    private static void SetFilterPosition(UIElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
    }

    private static void SetBatchSettingPosition(UIElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
    }

    private void GoProductsClick(object sender, RoutedEventArgs e) => Tabs.SelectedIndex = 0;

    private void DocumentPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(() => LocalizeFindPrompt(DocumentPreview)));
    }

    private static void LocalizeFindPrompt(DependencyObject parent)
    {
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, index);
            if (child is TextBlock text && text.Text.Contains("Type text to find", StringComparison.OrdinalIgnoreCase))
                text.Text = "Digite o texto para localizar...";
            LocalizeFindPrompt(child);
        }
    }

    private void ThemeToggleClick(object sender, RoutedEventArgs e)
    {
        darkTheme = !darkTheme;
        var resources = System.Windows.Application.Current.Resources;
        resources["CanvasBrush"] = CreateBrush(darkTheme ? "#151A20" : "#F5F7FA");
        resources["SurfaceBrush"] = CreateBrush(darkTheme ? "#202832" : "#FFFFFF");
        resources["BorderBrush"] = CreateBrush(darkTheme ? "#35414D" : "#E1E7EF");
        resources["BorderStrongBrush"] = CreateBrush(darkTheme ? "#4C5B68" : "#C7D1DD");
        resources["TextPrimaryBrush"] = CreateBrush(darkTheme ? "#E6EDF3" : "#233247");
        resources["TextSecondaryBrush"] = CreateBrush(darkTheme ? "#A7B3C2" : "#66758A");
        resources["AccentBrush"] = CreateBrush(darkTheme ? "#458C91" : "#347E83");
        resources["AccentHoverBrush"] = CreateBrush(darkTheme ? "#76B5B6" : "#286B70");
        resources["AccentSoftBrush"] = CreateBrush(darkTheme ? "#293B40" : "#EBF4F4");
        resources["SelectionBrush"] = CreateBrush(darkTheme ? "#30465A" : "#D6E8F7");
        resources["FocusRingBrush"] = CreateBrush(darkTheme ? "#80458C91" : "#80347E83");
        resources["DangerSoftBrush"] = CreateBrush(darkTheme ? "#402A2A" : "#FFF3F2");
        resources["DangerBorderBrush"] = CreateBrush(darkTheme ? "#72423F" : "#E8B8B4");
        resources["DangerTextBrush"] = CreateBrush(darkTheme ? "#FF9A90" : "#A12B24");
        ThemeToggle.ToolTip = darkTheme ? "Alternar para o tema claro" : "Alternar para o tema escuro";
        UpdateNavigationState();
    }

    private static SolidColorBrush CreateBrush(string color) => new((Color)ColorConverter.ConvertFromString(color));

    private void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        MinWidth = Math.Min(640, area.Width);
        MinHeight = Math.Min(420, area.Height);
        MaxWidth = area.Width;
        MaxHeight = area.Height;
        Width = Math.Min(1280, area.Width);
        Height = Math.Min(900, area.Height);
        Left = area.Left + Math.Max(0, (area.Width - Width) / 2);
        Top = area.Top + Math.Max(0, (area.Height - Height) / 2);
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) { App.Log(ex); MessageBox.Show(this, ex.Message, "Confira os dados", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private async Task RunAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { App.Log(ex); MessageBox.Show(this, ex.Message, "Confira os dados", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void ImportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Planilhas Excel|*.xls;*.xlsx", Multiselect = true };
        if (dialog.ShowDialog(this) != true) return;
        ImportButton.IsEnabled = false; importCancellation = new();
        var report = new StringBuilder();
        try
        {
            foreach (var path in dialog.FileNames)
            {
                Status.Text = $"Lendo {Path.GetFileName(path)}…";
                var cancellation = importCancellation.Token;
                var batch = await Task.Run(() => new VrImporter().Read(path, cancellation), cancellation);
                report.AppendLine($"{batch.FileName}: {batch.Items.Count} itens válidos, {batch.Issues.Count} erros.");
                foreach (var issue in batch.Issues) report.AppendLine($"  {issue.Sheet}, linha {issue.Row}: {issue.Message}");
                importReport = report.ToString();
                var zero = batch.Items.Count(x => x.Price <= 0);
                var message = $"{batch.FileName}\n\n{batch.Items.Count:N0} condições válidas\n{zero:N0} preços zerados (bloqueados para impressão)\n{batch.Families?.Count ?? 0:N0} famílias com descrição\n{batch.Issues.Count} linhas rejeitadas\n\nImportar os itens válidos?";
                if (batch.Items.Count == 0) { MessageBox.Show(this, "Nenhum item válido. Consulte o relatório."); continue; }
                if (MessageBox.Show(this, message, "Conferir importação", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) continue;
                cancellation.ThrowIfCancellationRequested();
                var imported = await Task.Run(() => store.Import(batch));
                report.AppendLine(imported ? "Importação concluída." : "Arquivo já importado; nenhuma duplicação (descrições de família foram atualizadas).");
            }
            RefreshImports(); RefreshProducts(); Status.Text = "Importação finalizada. Consulte o relatório para os detalhes.";
        }
        catch (OperationCanceledException) { report.AppendLine("Leitura cancelada."); Status.Text = "Leitura cancelada. Importações já confirmadas foram preservadas."; }
        catch (Exception ex) { App.Log(ex); report.AppendLine(ex.Message); MessageBox.Show(this, ex.Message, "Falha na importação"); }
        finally { importReport = report.ToString(); importCancellation.Dispose(); importCancellation = null; ImportButton.IsEnabled = true; }
    }
    private void CancelImportClick(object sender, RoutedEventArgs e) => importCancellation?.Cancel();
    private void ImportReportClick(object sender, RoutedEventArgs e)
    {
        new Window { Owner = this, Title = "Relatório da importação", Width = 850, Height = 550,
            Content = new TextBox { Text = importReport, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true } }.ShowDialog();
    }

    private void RefreshImports() => ImportsGrid.ItemsSource = store.ListImports().Select(x => new ImportRow(x)).ToList();
    private void RefreshImportsClick(object sender, RoutedEventArgs e) => Run(RefreshImports);
    private string BackupBeforeMaintenance()
    {
        var directory = Path.Combine(App.DataDirectory, "backups");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"antes-limpeza-{DateTime.Now:yyyyMMdd-HHmmss-fff}.db");
        store.Backup(path);
        return path;
    }
    private async void DeleteImportClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var rows = ImportsGrid.SelectedItems.OfType<ImportRow>().ToList();
        if (rows.Count == 0) throw new InvalidOperationException("Selecione uma ou mais importações (Ctrl/Shift+clique).");
        var withItems = rows.Count(x => x.Record.Managed);
        var registryOnly = rows.Count - withItems;
        var parts = new List<string>();
        if (withItems > 0)
            parts.Add($"{withItems} importação(ões) será(ão) excluída(s) junto com as condições exclusivas dela(s); itens compartilhados com outras importações são preservados");
        if (registryOnly > 0)
            parts.Add($"{registryOnly} sem itens associados terá(ão) só o registro removido, o que permite importar o arquivo de novo; nenhum produto é excluído");
        var names = string.Join(Environment.NewLine, rows.Take(6).Select(x => "• " + x.Name))
            + (rows.Count > 6 ? $"{Environment.NewLine}… e mais {rows.Count - 6}" : "");
        var question = $"{names}{Environment.NewLine}{Environment.NewLine}{string.Join("." + Environment.NewLine, parts)}.{Environment.NewLine}{Environment.NewLine}Continuar?";
        if (MessageBox.Show(this, question, "Confirmar exclusão", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        DeleteImportButton.IsEnabled = false;
        Status.Text = "Criando backup e excluindo importação(ões)…";
        try
        {
            var result = await Task.Run(() =>
            {
                var backup = BackupBeforeMaintenance();
                var removed = 0;
                foreach (var row in rows) removed += store.DeleteImport(row.Record.Hash);
                return (backup, removed);
            });
            var (backup, removed) = result;
            if (removed > 0) { basket.Clear(); InvalidatePreview(); }
            RefreshImports(); RefreshProducts();
            Status.Text = $"{rows.Count} importação(ões) tratada(s); {removed} condição(ões) removida(s). Backup: {backup}";
        }
        finally
        {
            DeleteImportButton.IsEnabled = true;
        }
    });
    private void ImportsGridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox || e.Key != Key.Delete) return;
        DeleteImportClick(sender, e); e.Handled = true;
    }
    private async void CleanExpiredClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var expired = store.CountExpired(today);
        if (expired == 0)
        {
            Status.Text = "Nenhuma oferta ou promoção vencida para limpar.";
            MessageBox.Show(this, "Não há ofertas ou promoções vencidas. (As vencidas também são removidas automaticamente ao abrir o programa.)",
                "Limpar condições vencidas", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show(this, $"Excluir {expired} ofertas e promoções vencidas antes de {today:dd/MM/yyyy}?\n\nO catálogo, os layouts e o histórico serão preservados.",
            "Limpar condições vencidas", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        CleanExpiredButton.IsEnabled = false;
        Status.Text = "Criando backup e removendo condições vencidas…";
        try
        {
            var result = await Task.Run(() =>
            {
                var backup = BackupBeforeMaintenance();
                var removed = store.DeleteExpired(today);
                return (backup, removed);
            });
            var (backup, removed) = result;
            basket.Clear(); InvalidatePreview(); RefreshImports(); RefreshProducts();
            Status.Text = $"Limpeza concluída: {removed} condições removidas. Backup: {backup}";
        }
        finally
        {
            CleanExpiredButton.IsEnabled = true;
        }
    });


    private void NewProductClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var item = new PriceItem("manual:" + Guid.NewGuid().ToString("N"), "1", "1", "",
            0, null, null, null, SourceKind.Catalog, null, 1, QuantityRule.UnitPrice,
            "Cadastro manual", "", 0);
        EditProductDialog(item, true);
    });
    private void EditProductClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var targets = Targets();
        if (targets.Count == 0) throw new InvalidOperationException("Marque ou destaque um produto, oferta ou promoção.");
        if (targets.Count > 1)
            throw new InvalidOperationException($"A edição funciona com um item por vez e há {targets.Count} selecionados. Desmarque os outros.");
        EditProductDialog(targets[0].Item, false);
    });

    private void ManageSectorsClick(object sender, RoutedEventArgs e) => Run(ManageSectorsDialog);

    private void ManageSectorsDialog()
    {
        var window = new Window
        {
            Owner = this, Title = "Gerenciar setores", Width = 520, Height = 460,
            MinWidth = 460, MinHeight = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var list = new ListBox { DisplayMemberPath = nameof(SectorInfo.Name) };
        var name = new TextBox { Margin = new Thickness(0, 8, 0, 0) };
        var add = new Button { Content = "Adicionar" };
        var rename = new Button { Content = "Renomear" };
        var remove = new Button { Content = "Excluir", Style = (Style)FindResource("DangerButton") };
        var up = new Button { Content = "Mover para cima" };
        var down = new Button { Content = "Mover para baixo" };
        IconButton.SetIconByKey(add, "Plus"); IconButton.SetIconByKey(rename, "Edit");
        IconButton.SetIconByKey(remove, "Delete"); IconButton.SetIconByKey(up, "ArrowUp");
        IconButton.SetIconByKey(down, "ArrowDown");
        void RefreshList()
        {
            list.ItemsSource = store.Sectors();
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }
        add.Click += (_, _) => Run(() =>
        {
            var sectors = store.Sectors();
            store.SaveSector(new SectorInfo(Guid.NewGuid().ToString("N"), name.Text.Trim(), sectors.Count));
            name.Clear(); RefreshList(); RefreshProducts(); RefreshBatchGrid();
        });
        rename.Click += (_, _) => Run(() =>
        {
            if (list.SelectedItem is not SectorInfo selected) throw new InvalidOperationException("Selecione um setor.");
            store.SaveSector(selected with { Name = name.Text.Trim() });
            name.Clear(); RefreshList(); RefreshProducts(); RefreshBatchGrid();
        });
        remove.Click += (_, _) => Run(() =>
        {
            if (list.SelectedItem is not SectorInfo selected) throw new InvalidOperationException("Selecione um setor.");
            if (MessageBox.Show(window, $"Excluir o setor '{selected.Name}'? Os produtos ficarão sem setor.",
                "Confirmar exclusão", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            store.DeleteSector(selected.Id);
            RefreshList(); RefreshProducts(); RefreshBatchGrid();
        });
        up.Click += (_, _) => Run(() =>
        {
            if (list.SelectedItem is not SectorInfo selected) throw new InvalidOperationException("Selecione um setor.");
            store.MoveSector(selected.Id, -1); RefreshList();
            list.SelectedItem = store.Sectors().FirstOrDefault(x => x.Id == selected.Id);
            RefreshBatchGrid();
        });
        down.Click += (_, _) => Run(() =>
        {
            if (list.SelectedItem is not SectorInfo selected) throw new InvalidOperationException("Selecione um setor.");
            store.MoveSector(selected.Id, 1); RefreshList();
            list.SelectedItem = store.Sectors().FirstOrDefault(x => x.Id == selected.Id);
            RefreshBatchGrid();
        });
        var actions = new WrapPanel();
        actions.Children.Add(add); actions.Children.Add(rename); actions.Children.Add(remove);
        actions.Children.Add(up); actions.Children.Add(down);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = "Nome do setor", Margin = new Thickness(0, 0, 0, 2) });
        panel.Children.Add(name); panel.Children.Add(actions); panel.Children.Add(list);
        window.Content = new DockPanel { Margin = new Thickness(14), Children = { panel } };
        RefreshList();
        window.ShowDialog();
    }

    private void AssignSectorClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var targets = Targets();
        if (targets.Count == 0) throw new InvalidOperationException("Marque ou destaque ao menos um produto.");
        var choices = new List<SectorChoice> { new("Sem setor", null) };
        choices.AddRange(store.Sectors().Select(x => new SectorChoice(x.Name, x.Id)));
        var window = new Window
        {
            Owner = this, Title = "Definir setor", Width = 420, Height = 220,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var combo = new ComboBox { ItemsSource = choices, DisplayMemberPath = nameof(SectorChoice.Label), SelectedIndex = 0 };
        var save = new Button { Content = "Salvar", Style = (Style)FindResource("PrimaryButton") };
        var cancel = new Button { Content = "Cancelar" };
        IconButton.SetIconByKey(save, "Save"); IconButton.SetIconByKey(cancel, "X");
        cancel.Click += (_, _) => window.DialogResult = false;
        save.Click += (_, _) => Run(() =>
        {
            var choice = (SectorChoice)combo.SelectedItem!;
            var codes = targets.Select(x => x.Item.Code).Distinct().ToList();
            store.SetProductSectorBulk(codes, choice.Id);
            foreach (var batchRow in basket.Where(x => codes.Contains(x.Item.Code)))
                batchRow.Item = batchRow.Item with { SectorName = choice.Id is null ? null : choice.Label };
            RefreshProducts(); RefreshBatchGrid(); InvalidatePreview();
            window.DialogResult = true;
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(save); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = $"Definir setor para {targets.Count} produto(s)", Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(combo); panel.Children.Add(buttons);
        window.Content = panel;
        window.ShowDialog();
    });
    private async void DeleteProductClick(object sender, RoutedEventArgs e) => await RunAsync(async () =>
    {
        var targets = Targets();
        if (targets.Count == 0) throw new InvalidOperationException("Marque ou destaque os registros que deseja excluir.");
        var nl = Environment.NewLine;
        var question = targets.Count == 1
            ? $"Excluir '{targets[0].Item.Description}'? O histórico já impresso será preservado."
            : $"Excluir {targets.Count} registros?{nl}{nl}"
              + string.Join(nl, targets.Take(6).Select(x => $"• {x.Item.DisplayCode} — {x.Item.Description}"))
              + (targets.Count > 6 ? $"{nl}… e mais {targets.Count - 6}" : "")
              + $"{nl}{nl}O histórico já impresso será preservado.";
        if (MessageBox.Show(this, question, "Confirmar exclusão", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var ids = targets.Select(x => x.Item.Id).ToHashSet();
        DeleteProductButton.IsEnabled = false;
        Status.Text = "Criando backup e excluindo registros…";
        try
        {
            var result = await Task.Run(() =>
            {
                var backup = BackupBeforeMaintenance();
                var removed = store.DeleteItems(ids);
                return (backup, removed);
            });
            var (backup, removed) = result;
            foreach (var row in basket.Where(x => ids.Contains(x.Item.Id)).ToList()) basket.Remove(row);
            InvalidatePreview(); RefreshProducts(); RefreshImports();
            Status.Text = $"{removed} registro(s) excluído(s). Backup: {backup}";
        }
        finally
        {
            DeleteProductButton.IsEnabled = true;
        }
    });
    private void EditProductDialog(PriceItem item, bool creating)
    {
        var window = new Window
        {
            Owner = this, Title = creating ? "Cadastrar produto / condição" : "Editar produto / condição",
            Width = 580, Height = 680, MinWidth = 500, MinHeight = 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var panel = new StackPanel { Margin = new Thickness(14) };
        var controls = new Dictionary<string, TextBox>();
        TextBox Field(string caption, string value)
        {
            panel.Children.Add(new TextBlock { Text = caption, Margin = new Thickness(0, 5, 0, 2) });
            var box = new TextBox { Text = value, MinWidth = 360 };
            panel.Children.Add(box); controls[caption] = box; return box;
        }
        Field("Código", item.DisplayCode);
        Field("Descrição", item.Description);
        Field("Subdescrição (opcional)", item.SubDescription ?? "");
        Field("Família", item.Family ?? "");
        Field("Descrição da família (opcional)", item.FamilyDescription ?? "");
        Field("Preço", item.Price.ToString(CultureInfo.CurrentCulture));
        Field("Preço normal (opcional)", item.NormalPrice?.ToString(CultureInfo.CurrentCulture) ?? "");
        Field("Quantidade", item.Quantity.ToString(CultureInfo.CurrentCulture));
        Field("Data início (dd/MM/aaaa, opcional)", item.Start?.ToString("dd/MM/yyyy") ?? "");
        Field("Data término (dd/MM/aaaa, opcional)", item.End?.ToString("dd/MM/yyyy") ?? "");
        Field("Código do grupo (opcional)", item.GroupCode ?? "");
        Field("Arquivo de origem", item.FileName);
        Field("Aba", item.Sheet);
        Field("Linha", item.Row.ToString(CultureInfo.InvariantCulture));
        panel.Children.Add(new TextBlock { Text = "Origem", Margin = new Thickness(0, 8, 0, 2) });
        var sources = new ComboBox { ItemsSource = Enum.GetValues<SourceKind>(), SelectedItem = item.Source };
        panel.Children.Add(sources);
        panel.Children.Add(new TextBlock { Text = "Regra da quantidade", Margin = new Thickness(0, 8, 0, 2) });
        var rules = new ComboBox { ItemsSource = Enum.GetValues<QuantityRule>(), SelectedItem = item.Rule };
        panel.Children.Add(rules);
        panel.Children.Add(new TextBlock { Text = "Setor", Margin = new Thickness(0, 8, 0, 2) });
        var sectorChoices = new List<SectorChoice> { new("Sem setor", null) };
        sectorChoices.AddRange(store.Sectors().Select(x => new SectorChoice(x.Name, x.Id)));
        var sector = new ComboBox
        {
            ItemsSource = sectorChoices,
            DisplayMemberPath = nameof(SectorChoice.Label),
            SelectedItem = sectorChoices.FirstOrDefault(x =>
                string.Equals(x.Label, item.SectorName, StringComparison.CurrentCultureIgnoreCase)) ?? sectorChoices[0]
        };
        panel.Children.Add(sector);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "Salvar alterações" };
        var cancel = new Button { Content = "Cancelar" };
        IconButton.SetIconByKey(save, "Save"); IconButton.SetIconByKey(cancel, "X");
        cancel.Click += (_, _) => window.DialogResult = false;
        save.Click += (_, _) =>
        {
            try
            {
                string Value(string key) => controls[key].Text.Trim();
                decimal ParseMoney(string key) => decimal.Parse(Value(key), NumberStyles.Number, CultureInfo.CurrentCulture);
                DateOnly? ParseDate(string key) => Value(key).Length == 0
                    ? null : DateOnly.ParseExact(Value(key), "dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"));
                var revised = item with
                {
                    DisplayCode = Value("Código"), Description = Value("Descrição"),
                    Family = Value("Família"),
                    SubDescription = Value("Subdescrição (opcional)") is { Length: > 0 } sub ? sub : null,
                    Price = ParseMoney("Preço"),
                    NormalPrice = Value("Preço normal (opcional)").Length == 0 ? null : ParseMoney("Preço normal (opcional)"),
                    Quantity = ParseMoney("Quantidade"),
                    Start = ParseDate("Data início (dd/MM/aaaa, opcional)"),
                    End = ParseDate("Data término (dd/MM/aaaa, opcional)"),
                    GroupCode = Value("Código do grupo (opcional)"),
                    FileName = Value("Arquivo de origem"), Sheet = Value("Aba"),
                    Row = int.Parse(Value("Linha"), CultureInfo.InvariantCulture),
                    Source = (SourceKind)sources.SelectedItem!,
                    Rule = (QuantityRule)rules.SelectedItem!
                };
                store.SaveItem(revised);
                var selectedSector = (SectorChoice)sector.SelectedItem!;
                store.SetProductSector(revised.DisplayCode, selectedSector.Id);
                var familyDescription = Value("Descrição da família (opcional)");
                if (revised.Family is { Length: > 0 } familyCode && familyDescription.Length > 0)
                    store.SaveFamily(new FamilyInfo(familyCode, familyDescription));
                foreach (var row in basket.Where(x => x.Item.Id == item.Id))
                    row.Item = revised with
                    {
                        Code = ProductCode.Normalize(revised.DisplayCode),
                        SectorName = selectedSector.Id is null ? null : selectedSector.Label
                    };
                InvalidatePreview(); BatchGrid.Items.Refresh(); RefreshProducts();
                window.DialogResult = true;
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException or OverflowException)
            {
                MessageBox.Show(window, ex.Message, "Revise os dados", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        buttons.Children.Add(save); buttons.Children.Add(cancel); panel.Children.Add(buttons);
        window.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        window.ShowDialog();
    }

    private void RefreshProducts() => _ = RefreshProductsAsync();
    private async Task RefreshProductsAsync()
    {
        var generation = ++productSearchGeneration;
        productSearchText = SearchText.Text;
        productSearchSource = SourceFilter.SelectedIndex == 0 ? null : (SourceKind)(SourceFilter.SelectedIndex - 1);
        productSearchOffset = 0;
        hasMoreProducts = true;
        allProducts.Clear();
        products.Clear();
        ProductsGrid.ItemsSource = products;
        var previous = FamilyFilter.SelectedItem as FamilyFilterOption;
        var previousSector = SectorFilter.SelectedItem as SectorFilterOption;
        try
        {
            var searchText = productSearchText;
            var searchSource = productSearchSource;
            var families = await Task.Run(() => store.SearchFamilies(searchText, searchSource));
            var sectors = await Task.Run(() => store.Sectors());
            if (generation != productSearchGeneration) return;
            var allFamilies = new FamilyFilterOption("Todas as famílias", FamilyFilterKind.All);
            var options = new List<FamilyFilterOption> { allFamilies };
            options.AddRange(families.Select(family => new FamilyFilterOption(family, FamilyFilterKind.Family, family)));
            options.Add(new FamilyFilterOption("Sem família", FamilyFilterKind.Unassigned));
            loadingFilters = true;
            FamilyFilter.ItemsSource = options;
            FamilyFilter.SelectedItem = previous is not null && options.Contains(previous) ? previous : allFamilies;
            var allSectors = new SectorFilterOption("Todos os setores", SectorFilterKind.All);
            var sectorOptions = new List<SectorFilterOption> { allSectors };
            sectorOptions.AddRange(sectors.Select(sector =>
                new SectorFilterOption(sector.Name, SectorFilterKind.Sector, sector.Name)));
            sectorOptions.Add(new SectorFilterOption("Sem setor", SectorFilterKind.Unassigned));
            SectorFilter.ItemsSource = sectorOptions;
            SectorFilter.SelectedItem = previousSector is not null && sectorOptions.Contains(previousSector)
                ? previousSector : allSectors;
            loadingFilters = false;
            ApplyProductFilters();
            await LoadProductsUntilVisibleAsync(generation);
        }
        catch (Exception ex)
        {
            loadingFilters = false;
            App.Log(ex);
            Status.Text = $"Falha ao carregar produtos: {ex.Message}";
        }
    }
    private void ProductFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (loadingFilters) return;
        ApplyProductFilters();
        _ = LoadProductsUntilVisibleAsync(productSearchGeneration);
    }
    private void ApplyProductFilters()
    {
        if (ProductsGrid is null || StatusFilter is null || FamilyFilter is null || SectorFilter is null) return;
        products.Clear();
        foreach (var row in allProducts.Where(MatchesProductFilters))
            products.Add(row);
        UpdateSelectionInfo();
        UpdateProductStatus();
    }
    private bool MatchesProductFilters(ProductRow row)
    {
        var family = FamilyFilter.SelectedItem as FamilyFilterOption;
        var sector = SectorFilter.SelectedItem as SectorFilterOption;
        var matchesSituation = StatusFilter.SelectedIndex switch
        {
            1 => !row.IsExpired,
            2 => row.IsExpired,
            3 => row.Level == "zero",
            _ => true
        };
        var matchesFamily = family is null || (family.Kind switch
        {
            FamilyFilterKind.All => true,
            FamilyFilterKind.Unassigned => string.IsNullOrWhiteSpace(row.Item.Family),
            _ => string.Equals(row.FamilyLabel, family.FamilyLabel, StringComparison.CurrentCultureIgnoreCase)
        });
        var matchesSector = sector is null || (sector.Kind switch
        {
            SectorFilterKind.All => true,
            SectorFilterKind.Unassigned => string.IsNullOrWhiteSpace(row.Item.SectorName),
            _ => string.Equals(row.Item.SectorName, sector.SectorName, StringComparison.CurrentCultureIgnoreCase)
        });
        return matchesSituation && matchesFamily && matchesSector;
    }
    private async Task LoadNextProductsPageAsync(int generation)
    {
        if (generation != productSearchGeneration || loadingProductsPage || !hasMoreProducts) return;
        loadingProductsPage = true;
        try
        {
            var offset = productSearchOffset;
            var searchText = productSearchText;
            var searchSource = productSearchSource;
            var items = await Task.Run(() => store.SearchPage(searchText, searchSource, offset, ProductPageSize));
            if (generation != productSearchGeneration) return;
            productSearchOffset += items.Count;
            hasMoreProducts = items.Count == ProductPageSize;
            var rows = items.Select(x => new ProductRow(x)).ToList();
            foreach (var row in rows)
            {
                row.PropertyChanged += OnProductRowChanged;
                allProducts.Add(row);
                if (MatchesProductFilters(row)) products.Add(row);
            }
            UpdateSelectionInfo();
            UpdateProductStatus();
        }
        catch (Exception ex)
        {
            if (generation == productSearchGeneration)
            {
                App.Log(ex);
                hasMoreProducts = false;
                Status.Text = $"Falha ao carregar produtos: {ex.Message}";
            }
        }
        finally
        {
            loadingProductsPage = false;
            if (generation != productSearchGeneration)
                _ = LoadProductsUntilVisibleAsync(productSearchGeneration);
        }
    }
    private async Task LoadProductsUntilVisibleAsync(int generation)
    {
        if (loadingProductsPage) return;
        while (generation == productSearchGeneration && products.Count == 0 && hasMoreProducts)
            await LoadNextProductsPageAsync(generation);
    }
    private void ProductsScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer scroll
            && scroll.VerticalOffset + scroll.ViewportHeight >= scroll.ExtentHeight - 80)
            _ = LoadNextProductsPageAsync(productSearchGeneration);
    }
    private void UpdateProductStatus()
    {
        var hidden = allProducts.Count - products.Count;
        var batchCount = spreadsheetBatch?.ResolvedItems?.Sum(x => x.Copies) ?? basket.Sum(x => x.Copies);
        Status.Text = $"{products.Count} condições exibidas{(hidden > 0 ? $" ({hidden} ocultas pelos filtros)" : "")} • "
            + (hasMoreProducts ? "role para carregar mais" : "fim dos resultados")
            + $" • {batchCount} placas no lote.";
    }
    private void SearchClick(object sender, RoutedEventArgs e) => Run(RefreshProducts);
    private void SearchKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) Run(RefreshProducts); }
    private IReadOnlyList<ProductRow> Targets()
    {
        var marked = products.Where(x => x.Selected).ToList();
        return marked.Count > 0 ? marked : ProductsGrid.SelectedItems.OfType<ProductRow>().ToList();
    }
    private bool bulkMarking;
    private void OnProductRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!bulkMarking && e.PropertyName == nameof(ProductRow.Selected)) UpdateSelectionInfo();
    }
    private void SetMarked(IEnumerable<ProductRow> rows, bool value)
    {
        bulkMarking = true;
        try { foreach (var row in rows) row.Selected = value; }
        finally { bulkMarking = false; }
        UpdateSelectionInfo();
    }
    private void ProductsSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelectionInfo();
    private void UpdateSelectionInfo()
    {
        if (ProductsGrid is null || SelectionInfo is null || AddFamiliesButton is null || AddGroupsButton is null) return;
        var marked = products.Count(x => x.Selected);
        var highlighted = ProductsGrid.SelectedItems.Count;
        var count = marked > 0 ? marked : highlighted;
        SelectionInfo.Text = marked > 0 ? $"{marked} marcado(s): as ações valem para os marcados."
            : highlighted > 0 ? $"{highlighted} destacado(s): as ações valem para os destacados."
            : "Nenhum item selecionado: marque as caixas ou destaque linhas.";
        EditProductButton.IsEnabled = count == 1;
        ProductImageButton.IsEnabled = count == 1;
        FamilyImageButton.IsEnabled = Targets().Any(x => !string.IsNullOrWhiteSpace(x.Item.Family));
        DeleteProductButton.IsEnabled = count > 0;
        AddToBatchButton.IsEnabled = count > 0;
        AddFamiliesButton.IsEnabled = count > 0;
        AddGroupsButton.IsEnabled = Targets().Any(x => x.Item.Source == SourceKind.Promotion && !string.IsNullOrWhiteSpace(x.Item.GroupCode));
    }
    private void ProductsGridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox) return;
        if (e.Key == Key.Space)
        {
            var rows = ProductsGrid.SelectedItems.OfType<ProductRow>().ToList();
            if (rows.Count == 0) return;
            SetMarked(rows, !rows.All(x => x.Selected));
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && DeleteProductButton.IsEnabled)
        {
            DeleteProductClick(sender, e); e.Handled = true;
        }
    }
    private void MarkAllHeaderClick(object sender, RoutedEventArgs e) => SetMarked(products, ((CheckBox)sender).IsChecked == true);
    private void SelectAllClick(object sender, RoutedEventArgs e) => SetMarked(products, true);
    private void ClearSelectionClick(object sender, RoutedEventArgs e) => SetMarked(allProducts, false);
    private void MarkHighlightedClick(object sender, RoutedEventArgs e) => SetMarked(ProductsGrid.SelectedItems.OfType<ProductRow>().ToList(), true);

    private int ReadCopies()
    {
        ProductsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
        return int.TryParse(CopiesText.Text, out var copies) && copies is >= 1 and <= 500
            ? copies : throw new InvalidOperationException("Informe de 1 a 500 cópias por item.");
    }
    private void UpsertBatch(PriceItem item, int copies)
    {
        preserveBatchOrder = false;
        if (spreadsheetBatch is not null)
        {
            spreadsheetBatch = null;
            unmarkedPlates.Clear();
            RefreshBatchGrid();
        }
        var existing = basket.FirstOrDefault(x => x.Item.Id == item.Id);
        if (existing is null) basket.Add(new(item, copies));
        else { existing.Item = item; existing.Copies = copies; }
    }
    private void ShowSkipped(string title, string intro, IReadOnlyCollection<string> lines)
    {
        var nl = Environment.NewLine;
        var text = intro + nl + nl + string.Join(nl, lines.Take(12).Select(x => "• " + x))
            + (lines.Count > 12 ? $"{nl}… e mais {lines.Count - 12}." : "");
        MessageBox.Show(this, text, title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static (string? SectorName, bool Different) SectorForMembers(
        IReadOnlyList<PriceItem> items, IReadOnlyList<SectorInfo> sectors)
    {
        var names = items.Select(x => x.SectorName)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        var chosen = items
            .OrderBy(x => SectorOrdering.Rank(x.SectorName, sectors))
            .ThenBy(x => x.Description, StringComparer.CurrentCultureIgnoreCase)
            .First().SectorName;
        return (chosen, names.Count > 1);
    }

    private void AddToBatchClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var copies = ReadCopies();
        var chosen = Targets();
        if (chosen.Count == 0) throw new InvalidOperationException("Marque ou destaque ao menos um produto.");
        var accepted = new List<ProductRow>(); var skipped = new List<string>();
        foreach (var group in chosen.GroupBy(x => x.Item.Code))
        {
            if (group.Count() > 1)
            {
                skipped.AddRange(group.Select(x => $"{x.Item.DisplayCode} — {x.Item.Description}: mais de uma condição escolhida ({x.Origin}); escolha só uma"));
                continue;
            }
            var row = group.Single();
            if (basket.Any(b => b.Item.Code == row.Item.Code && b.Item.Id != row.Item.Id))
            {
                skipped.Add($"{row.Item.DisplayCode} — {row.Item.Description}: já há outra condição deste produto no lote");
                continue;
            }
            accepted.Add(row);
        }
        foreach (var row in accepted) UpsertBatch(row.Item, copies);
        SetMarked(accepted, false); 
        BatchGrid.Items.Refresh(); InvalidatePreview();
        Status.Text = $"{accepted.Count} produto(s) adicionado(s); {basket.Count} no lote. Escolha o layout na aba Lote e impressão.";
        if (skipped.Count > 0)
            ShowSkipped(accepted.Count > 0 ? "Alguns itens ficaram de fora" : "Nada foi adicionado",
                accepted.Count > 0 ? "Os demais foram adicionados. Estes continuam marcados:" : "Estes itens não puderam entrar no lote:", skipped);
    });

    private void AddFamiliesToBatchClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var copies = ReadCopies();
        var chosen = Targets();
        if (chosen.Count == 0) throw new InvalidOperationException("Marque ou destaque ao menos um produto de cada família.");
        var keyed = chosen.Select(x => (Row: x, Key: FamilyPlates.Key(x.Item))).ToList();
        var skipped = keyed.Where(x => x.Key is null)
            .Select(x => $"{x.Row.Item.DisplayCode} — {x.Row.Item.Description}: sem família nem grupo de promoção com descrição").ToList();
        var plates = new List<PriceItem>(); var used = new List<ProductRow>();
        var sectorWarnings = new List<string>();
        var sectors = store.Sectors();
        foreach (var group in keyed.Where(x => x.Key is not null).GroupBy(x => x.Key!))
        {
            var rows = group.Select(x => x.Row).ToList();
            try
            {
                var members = rows.Select(x => x.Item).ToList();
                var plate = FamilyPlates.Build(members);
                var (sectorName, different) = SectorForMembers(members, sectors);
                plate = plate with { SectorName = sectorName };
                if (different)
                    sectorWarnings.Add($"{plate.Description}: setores diferentes; usada a opção que vem primeiro na ordem.");
                if (basket.Any(b => b.Item.Code == plate.Code && b.Item.Id != plate.Id))
                    throw new InvalidOperationException("já há outra condição desta família no lote.");
                plates.Add(plate); used.AddRange(rows);
            }
            catch (InvalidOperationException ex)
            {
                var label = !string.IsNullOrWhiteSpace(rows[0].Item.Family) ? $"Família {rows[0].FamilyLabel}"
                    : $"Grupo {rows[0].Item.GroupCode} - {rows[0].Item.GroupDescription}";
                skipped.Add($"{label}: {ex.Message}");
            }
        }
        foreach (var plate in plates) UpsertBatch(plate, copies);
        SetMarked(used, false); 
        BatchGrid.Items.Refresh(); InvalidatePreview();
        Status.Text = $"{plates.Count} placa(s) de família/grupo adicionada(s); {basket.Count} no lote. Escolha o layout na aba Lote e impressão.";
        if (skipped.Count > 0)
            ShowSkipped(plates.Count > 0 ? "Alguns itens ficaram de fora" : "Nenhuma placa de família foi criada",
                plates.Count > 0 ? "As placas possíveis foram adicionadas. Estes itens continuam marcados:" : "Estes itens não puderam virar placa de família:", skipped);
        if (sectorWarnings.Count > 0)
            ShowSkipped("Setores divergentes", "As placas foram criadas usando o setor que vem primeiro na ordem:", sectorWarnings);
    });

    private void AddGroupsToBatchClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var copies = ReadCopies();
        var chosen = Targets();
        if (chosen.Count == 0) throw new InvalidOperationException("Marque ou destaque ao menos um produto de promoção.");
        var keyed = chosen.Select(x => (Row: x,
            Key: x.Item.Source == SourceKind.Promotion && !string.IsNullOrWhiteSpace(x.Item.GroupCode)
                ? FamilyCode.Key(x.Item.GroupCode) : null)).ToList();
        var skipped = keyed.Where(x => x.Key is null)
            .Select(x => $"{x.Row.Item.DisplayCode} — {x.Row.Item.Description}: não pertence a um grupo de promoção").ToList();
        var plates = new List<PriceItem>();
        var used = new List<ProductRow>();
        var sectorWarnings = new List<string>();
        var sectors = store.Sectors();
        foreach (var group in keyed.Where(x => x.Key is not null).GroupBy(x => x.Key!))
        {
            var rows = group.Select(x => x.Row).ToList();
            try
            {
                var members = rows.Select(x => x.Item).ToList();
                var plate = GroupPlates.Build(members);
                var (sectorName, different) = SectorForMembers(members, sectors);
                plate = plate with { SectorName = sectorName };
                if (different)
                    sectorWarnings.Add($"{plate.Description}: setores diferentes; usada a opção que vem primeiro na ordem.");
                if (basket.Any(b => b.Item.Code == plate.Code && b.Item.Id != plate.Id))
                 throw new InvalidOperationException("já há outra condição deste grupo no lote.");
                plates.Add(plate);
                used.AddRange(rows);
            }
            catch (InvalidOperationException ex)
            {
                skipped.Add($"Grupo {rows[0].Item.GroupCode} - {rows[0].Item.GroupDescription}: {ex.Message}");
            }
        }
        foreach (var plate in plates) UpsertBatch(plate, copies);
        SetMarked(used, false);
        BatchGrid.Items.Refresh(); InvalidatePreview();
        Status.Text = $"{plates.Count} placa(s) de grupo adicionada(s); {basket.Count} no lote. Escolha o layout na aba Lote e impressão.";
        if (skipped.Count > 0)
            ShowSkipped(plates.Count > 0 ? "Alguns grupos ficaram de fora" : "Nenhuma placa de grupo foi criada",
                plates.Count > 0 ? "As placas possíveis foram adicionadas. Estes itens continuam marcados:" : "Estes itens não puderam virar placa de grupo:", skipped);
        if (sectorWarnings.Count > 0)
            ShowSkipped("Setores divergentes", "As placas foram criadas usando o setor que vem primeiro na ordem:", sectorWarnings);
    });

    private void RefreshTemplates(string? selectedId = null)
    {
        var templates = store.Templates();
        TemplatesBox.ItemsSource = templates;
        TemplatesBox.SelectedItem = templates.FirstOrDefault(x => x.Id == selectedId) ?? templates.FirstOrDefault();
        if (spreadsheetBatch is not null) return;
        BatchTemplateBox.ItemsSource = templates;
        BatchTemplateBox.SelectedItem = TemplatesBox.SelectedItem;
        if (templates.Count == 0) ConfigureOfferTitle(OfferTitleBox, BatchFieldWarning, null);
    }

    private void SelectBatchSnapshot(PlateTemplate snapshot)
    {
        var templates = store.Templates();
        templates.RemoveAll(template => template.Id == snapshot.Id);
        templates.Add(snapshot);
        BatchTemplateBox.ItemsSource = templates;
        BatchTemplateBox.SelectedItem = snapshot;
    }

    private static string BatchFieldConflictWarning(PlateTemplate template)
    {
        var conflicts = PlateRules.BatchTokens.Where(field => !PlateRules.IsBatchField(template, field))
            .Select(field => "{" + field + "}").ToList();
        return conflicts.Count == 0 ? "" :
            $"Campos personalizados preservados neste layout ({string.Join(", ", conflicts)}). Os valores vêm da planilha.";
    }

    private static void ConfigureOfferTitle(TextBox box, TextBlock warning, PlateTemplate? template)
    {
        box.IsEnabled = template is not null && PlateRules.UsesOfferTitle(template);
        box.ToolTip = box.IsEnabled ? "Até 40 caracteres para todas as placas do lote."
            : template is not null && !PlateRules.IsBatchField(template, "titulo_oferta")
                ? "Neste layout, {titulo_oferta} é um campo personalizado da planilha."
                : "Para habilitar, insira {titulo_oferta} no layout da placa.";
        warning.Text = template is null ? "" : BatchFieldConflictWarning(template);
        warning.Visibility = warning.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
    private void TemplateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TemplatesBox.SelectedItem is not PlateTemplate selected) return;
        editing = JsonSerializer.Deserialize<PlateTemplate>(JsonSerializer.Serialize(selected))!;
        BindEditor();
    }
    private void BindEditor()
    {
        previewTimer.Stop();
        BindDesigner();
    }
    private void CommitEditor()
    {
        Keyboard.ClearFocus(); 
        if (editing is null) throw new InvalidOperationException("Crie ou selecione um modelo.");
        PlateRules.ValidateTemplate(editing);
    }
    private static bool HasValidationError(DependencyObject parent)
    {
        if (Validation.GetHasError(parent)) return true;
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            if (HasValidationError(System.Windows.Media.VisualTreeHelper.GetChild(parent, i))) return true;
        return false;
    }
    private static PriceItem Example() => new("sample", "21513", "021513", "PILHA PANASONIC SUPER HYPER AA C/4UN", 5.69m, 7.99m,
        DateOnly.FromDateTime(DateTime.Today), DateOnly.FromDateTime(DateTime.Today.AddDays(30)), SourceKind.Offer, null, 1,
        QuantityRule.UnitPrice, "Exemplo", "", 0, null, "Pilha alcalina • pacote com 4 unidades");
    private void QueueEditorPreview()
    {
        if (editing is null) return;
        previewTimer.Stop();
        previewTimer.Start();
    }
    private void NewTemplateClick(object sender, RoutedEventArgs e) { editing = PlateTemplate.Default(); editing.Name = "Novo layout"; BindEditor(); }
    private void DuplicateTemplateClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        CommitEditor(); editing!.Id = Guid.NewGuid().ToString("N"); editing.Name += " — cópia"; BindEditor();
    });
    private void SaveTemplateClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        CommitEditor(); store.SaveTemplate(editing!); var id = editing!.Id;
        RefreshTemplates(id); InvalidatePreview(); Status.Text = "Layout salvo. Ele pode ser aplicado a todos os produtos do lote.";
    });
    private void DeleteTemplateClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (editing is null) return;
        if (MessageBox.Show(this, $"Excluir o layout '{editing.Name}'? O histórico será preservado.", "Excluir layout", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        store.DeleteTemplate(editing.Id); editing = null; BindDesigner(); RefreshTemplates(); InvalidatePreview();
    });
    private void ExportTemplateClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        CommitEditor(); var dialog = new SaveFileDialog { Filter = "Layout JSON|*.json", FileName = "layout-placa.json" };
        if (dialog.ShowDialog(this) == true) File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(editing, JsonOptions));
    });
    private void ImportTemplateClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var dialog = new OpenFileDialog { Filter = "Layout JSON|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        if (new FileInfo(dialog.FileName).Length > 1_000_000) throw new InvalidOperationException("Layout excede 1 MB.");
        var template = JsonSerializer.Deserialize<PlateTemplate>(File.ReadAllText(dialog.FileName)) ?? throw new InvalidDataException("Layout vazio.");
        PlateRules.ValidateTemplate(template); template.Id = Guid.NewGuid().ToString("N");
        store.SaveTemplate(template); RefreshTemplates(template.Id);
    });
    private void AddImageElementClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.ContextMenu is null) return;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }
    private void RequireEditingTemplate()
    {
        if (editing is null) throw new InvalidOperationException("Abra ou crie um layout antes de adicionar elementos.");
    }
    private static double AspectOf(byte[]? bytes)
        => ToBitmap(bytes) is { PixelHeight: > 0 } bitmap ? (double)bitmap.PixelWidth / bitmap.PixelHeight : 1;
    private void AddImageElement(string imageId, double aspect = 1)
    {
        RequireEditingTemplate();
        var box = Math.Min(40, Math.Min(editing!.WidthMm, editing.HeightMm));
        var width = aspect >= 1 ? box : box * aspect;
        var height = aspect >= 1 ? box / aspect : box;
        var element = new PlateElement
        {
            IsImage = true, Text = "", ImageId = imageId, X = 5, Y = 5, Background = "#00FFFFFF",
            Width = Math.Max(1, Math.Round(width, 1)), Height = Math.Max(1, Math.Round(height, 1))
        };
        AddElement(element);
    }
    private void InsertImageFromFileClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        RequireEditingTemplate();
        var dialog = new OpenFileDialog { Filter = ImageFilter, Title = "Inserir imagem no layout" };
        if (dialog.ShowDialog(this) != true) return;
        var id = AddImageFile(dialog.FileName); 
        renderer.ClearImageCache(); RefreshImages();
        AddImageElement(id, AspectOf(store.GetImage(id)));
    });
    private void InsertImageFromLibraryClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        RequireEditingTemplate();
        var (ok, id) = PickImageDialog("Escolher imagem para o layout", null);
        if (!ok || id is null) return;
        AddImageElement(id, AspectOf(store.GetImage(id)));
    });
    private void InsertProductImageSlotClick(object sender, RoutedEventArgs e) => Run(() => AddImageElement(ImageSources.Product));
    private void InsertFamilyImageSlotClick(object sender, RoutedEventArgs e) => Run(() => AddImageElement(ImageSources.Family));
    private void InsertProductOrFamilySlotClick(object sender, RoutedEventArgs e) => Run(() => AddImageElement(ImageSources.ProductOrFamily));

    internal static System.Windows.Media.Imaging.BitmapImage? ToBitmap(byte[]? bytes, int decodeWidth = 0)
    {
        if (bytes is not { Length: > 0 }) return null;
        var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit();
        image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        if (decodeWidth > 0) image.DecodePixelWidth = decodeWidth;
        image.StreamSource = new MemoryStream(bytes);
        image.EndInit(); image.Freeze();
        return image;
    }

    private void RefreshImages()
    {
        var infos = store.Images();
        ImagesGrid.ItemsSource = infos.Select(x => new ImageRow(x)).ToList();
        SetImageChoices(infos);
    }
    private void RefreshImageChoices() => SetImageChoices(store.Images());
    private void SetImageChoices(List<ImageInfo> infos)
    {
        imageChoices = [
            new(ImageSources.Product, "(imagem do produto)"),
            new(ImageSources.Family, "(imagem da família)"),
            new(ImageSources.ProductOrFamily, "(do produto; se não houver, da família)"),
            .. infos.Select(x => new ImageChoice(x.Id, x.Name))];
        RefreshInspectorImageChoices();
    }
    private void NotifyImagesChanged()
    {
        renderer.ClearImageCache(); RefreshImages(); RefreshProducts(); InvalidatePreview(); QueueEditorPreview();
    }

    private string AddImageFile(string path, string? name = null)
    {
        var info = new FileInfo(path);
        if (info.Length > 30 * 1024 * 1024) throw new InvalidOperationException($"{info.Name}: arquivo maior que 30 MB.");
        var source = File.ReadAllBytes(path);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(source));
        if (store.FindImage(hash) is { } existing) return existing;
        byte[] data, thumbnail;
        try { (data, thumbnail) = ImageTools.Prepare(source); }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException
            or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            throw new InvalidOperationException($"{info.Name}: não é uma imagem válida ({ex.Message}).");
        }
        return store.AddImage(name ?? Path.GetFileNameWithoutExtension(path), hash, data, thumbnail);
    }

    private void AddImageClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var dialog = new OpenFileDialog { Filter = ImageFilter, Multiselect = true, Title = "Adicionar imagens à biblioteca" };
        if (dialog.ShowDialog(this) != true) return;
        var added = 0; var problems = new List<string>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var file in dialog.FileNames)
            {
                try { AddImageFile(file); added++; }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { problems.Add(ex.Message); }
            }
        }
        finally { Mouse.OverrideCursor = null; }
        NotifyImagesChanged();
        Status.Text = $"{added} imagem(ns) na biblioteca.";
        if (problems.Count > 0)
            MessageBox.Show(this, string.Join(Environment.NewLine, problems.Take(8)), "Algumas imagens não foram adicionadas", MessageBoxButton.OK, MessageBoxImage.Warning);
    });

    private void ImportImageFolderClick(object sender, RoutedEventArgs e) => Run(() => ImportImageFolder(false));
    private void ImportFamilyImageFolderClick(object sender, RoutedEventArgs e) => Run(() => ImportImageFolder(true));
    private void ImportImageFolder(bool forFamilies)
    {
        var target = forFamilies ? "família" : "produto";
        var dialog = new OpenFolderDialog { Title = $"Pasta com imagens nomeadas pelo código da {target} (ex.: 10486.jpg)" };
        if (dialog.ShowDialog(this) != true) return;
        var files = Directory.EnumerateFiles(dialog.FolderName)
            .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList();
        if (files.Count == 0) throw new InvalidOperationException("Nenhuma imagem (png, jpg, bmp, gif, tif) encontrada na pasta.");
        int linked = 0, skipped = 0; var problems = new List<string>();
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var file in files)
            {
                var code = Path.GetFileNameWithoutExtension(file).Trim();
                if (code.Length == 0 || !code.All(char.IsAsciiDigit)) { skipped++; continue; }
                try
                {
                    var imageId = AddImageFile(file);
                    if (forFamilies) store.SetFamilyImage(code, imageId);
                    else store.SetProductImage(ProductCode.Normalize(code), imageId);
                    linked++;
                }
                catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException) { problems.Add(ex.Message); }
            }
        }
        finally { Mouse.OverrideCursor = null; }
        NotifyImagesChanged();
        var summary = $"{linked} imagem(ns) vinculada(s) a {(forFamilies ? "famílias" : "produtos")} pelo código.";
        var text = summary;
        if (skipped > 0) text += $"{Environment.NewLine}{skipped} arquivo(s) ignorado(s): o nome não é apenas o código da {target}.";
        if (problems.Count > 0) text += $"{Environment.NewLine}{problems.Count} com problema:{Environment.NewLine}" + string.Join(Environment.NewLine, problems.Take(8));
        Status.Text = summary;
        MessageBox.Show(this, text, "Importar imagens da pasta", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void DeleteImageClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var rows = ImagesGrid.SelectedItems.OfType<ImageRow>().ToList();
        if (rows.Count == 0) throw new InvalidOperationException("Selecione uma ou mais imagens (Ctrl/Shift+clique).");
        var question = rows.Count == 1 ? $"Excluir a imagem '{rows[0].Name}'?" : $"Excluir {rows.Count} imagens?";
        var linked = rows.Sum(x => x.Products + x.Families);
        if (linked > 0) question += $"{Environment.NewLine}{Environment.NewLine}{linked} vínculo(s) com produtos ou famílias será(ão) removido(s).";
        if (MessageBox.Show(this, question, "Excluir imagem", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        var deleted = 0; var failed = new List<string>();
        foreach (var row in rows)
        {
            try { store.DeleteImage(row.Id); deleted++; }
            catch (InvalidOperationException ex) { failed.Add($"{row.Name}: {ex.Message}"); }
        }
        NotifyImagesChanged();
        Status.Text = $"{deleted} imagem(ns) excluída(s) da biblioteca.";
        if (failed.Count > 0) ShowSkipped("Algumas imagens não foram excluídas", "Estas imagens continuam na biblioteca:", failed);
    });
    private void ImagesGridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox || e.Key != Key.Delete) return;
        DeleteImageClick(sender, e); e.Handled = true;
    }
    private void ImagesCellEditEnding(object sender, DataGridCellEditEndingEventArgs e) => Run(() =>
    {
        if (e.EditAction != DataGridEditAction.Commit || e.Row.Item is not ImageRow row || e.EditingElement is not TextBox box) return;
        var name = box.Text.Trim();
        if (name.Length == 0) { e.Cancel = true; throw new InvalidOperationException("O nome da imagem não pode ficar vazio."); }
        store.RenameImage(row.Id, name);
        Dispatcher.BeginInvoke(new Action(RefreshImageChoices));
    });

    private void ProductImageClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var targets = Targets();
        if (targets.Count == 0) throw new InvalidOperationException("Marque ou destaque o produto.");
        if (targets.Count > 1)
            throw new InvalidOperationException($"A imagem é definida para um produto por vez e há {targets.Count} selecionados. Para muitos produtos, use a aba Imagens e importe uma pasta com arquivos nomeados pelo código.");
        var row = targets[0];
        var (ok, imageId) = PickImageDialog($"Imagem do produto {row.Item.DisplayCode}", row.Item.ImageId);
        if (!ok) return;
        store.SetProductImage(row.Item.Code, imageId);
        var marked = allProducts.Where(x => x.Selected).Select(x => x.Item.Id).ToHashSet();
        NotifyImagesChanged();
        SetMarked(allProducts.Where(x => marked.Contains(x.Item.Id)), true);
        Status.Text = imageId is null
            ? "Imagem do produto removida."
            : "Imagem vinculada ao produto (vale para catálogo, ofertas e promoções dele).";
    });

    private void FamilyImageClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var targets = Targets();
        var families = targets.Where(x => !string.IsNullOrWhiteSpace(x.Item.Family))
            .GroupBy(x => FamilyCode.Key(x.Item.Family!)).ToList();
        if (families.Count == 0) throw new InvalidOperationException("Os itens selecionados não têm família.");
        var first = families[0].First();
        var title = families.Count == 1 ? $"Imagem da família {first.FamilyLabel}" : $"Imagem de {families.Count} famílias";
        var (ok, imageId) = PickImageDialog(title, families.Count == 1 ? first.Item.FamilyImageId : null);
        if (!ok) return;
        foreach (var family in families) store.SetFamilyImage(family.First().Item.Family!, imageId);
        var marked = allProducts.Where(x => x.Selected).Select(x => x.Item.Id).ToHashSet();
        NotifyImagesChanged();
        SetMarked(allProducts.Where(x => marked.Contains(x.Item.Id)), true);
        var withoutFamily = targets.Count - families.Sum(g => g.Count());
        Status.Text = (imageId is null ? "Imagem removida de " : "Imagem vinculada a ") + $"{families.Count} família(s)"
            + (withoutFamily > 0 ? $"; {withoutFamily} item(ns) sem família foram ignorados." : ".");
    });

    private (bool Ok, string? ImageId) PickImageDialog(string title, string? currentId)
    {
        var window = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height, Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false
        };
        var combo = new ComboBox { DisplayMemberPath = nameof(ImageChoice.Name), SelectedValuePath = nameof(ImageChoice.Id), Margin = new Thickness(0, 0, 0, 8) };
        var preview = new Image { Height = 180, Stretch = System.Windows.Media.Stretch.Uniform, Margin = new Thickness(0, 10, 0, 10) };
        (bool Ok, string? ImageId) result = (false, null);
        void Load(string? selected)
        {
            var choices = new List<ImageChoice> { new("", "(sem imagem)") };
            choices.AddRange(store.Images().Select(i => new ImageChoice(i.Id, i.Name)));
            combo.ItemsSource = choices;
            combo.SelectedValue = string.IsNullOrWhiteSpace(selected) ? "" : selected;
        }
        combo.SelectionChanged += (_, _) =>
            preview.Source = combo.SelectedValue is string chosen && chosen.Length > 0 ? ToBitmap(store.GetImage(chosen), 360) : null;
        var add = new Button { Content = "Adicionar nova imagem…", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3) };
        IconButton.SetIconByKey(add, "Plus");
        add.Click += (_, _) => Run(() =>
        {
            var dialog = new OpenFileDialog { Filter = ImageFilter, Title = "Escolher imagem" };
            if (dialog.ShowDialog(window) != true) return;
            var newId = AddImageFile(dialog.FileName);
            renderer.ClearImageCache(); RefreshImages(); Load(newId);
        });
        var save = new Button { Content = "Salvar", IsDefault = true, Width = 90, Margin = new Thickness(0, 0, 8, 0) };
        IconButton.SetIconByKey(save, "Save");
        save.Click += (_, _) =>
        {
            result = (true, combo.SelectedValue is string chosen && chosen.Length > 0 ? chosen : null);
            window.DialogResult = true;
        };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Width = 90 };
        IconButton.SetIconByKey(cancel, "X");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(save); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "Escolha a imagem na biblioteca:", Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(combo); panel.Children.Add(add); panel.Children.Add(preview); panel.Children.Add(buttons);
        window.Content = panel;
        Load(currentId);
        window.ShowDialog();
        return result;
    }

    private static List<FontChoice>? fontChoices;

    private string? PickFontDialog(string? current)
    {
        var fonts = fontChoices ??= System.Windows.Media.Fonts.SystemFontFamilies
            .Select(f => new FontChoice(f.Source, f))
            .GroupBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).Select(g => g.First())
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        var window = new Window
        {
            Title = "Escolher tipo de letra", Width = 400, Height = 560, Owner = this, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, MinWidth = 320, MinHeight = 380
        };
        var search = new TextBox { Margin = new Thickness(0, 0, 0, 4), ToolTip = "Digite para filtrar a lista" };
        var info = new TextBlock { Foreground = System.Windows.Media.Brushes.Gray, Margin = new Thickness(2, 0, 0, 6) };
        var list = new ListBox { ItemsSource = fonts };
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(FontChoice.Name)));
        text.SetBinding(TextBlock.FontFamilyProperty, new System.Windows.Data.Binding(nameof(FontChoice.Family)));
        text.SetValue(TextBlock.FontSizeProperty, 16.0);
        text.SetValue(TextBlock.PaddingProperty, new Thickness(6, 3, 6, 3));
        list.ItemTemplate = new DataTemplate { VisualTree = text };
        VirtualizingPanel.SetIsVirtualizing(list, true);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(list, true);

        var preview = new TextBlock
        {
            Text = "OFERTA R$ 12,99 — Pão de queijo 350 ml", FontSize = 22, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 8), MinHeight = 64
        };
        var use = new Button { Content = "Usar", IsDefault = true, Width = 90, Margin = new Thickness(0, 0, 8, 0) };
        var typed = new Button { Content = "Usar o texto digitado", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 3, 10, 3) };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, Width = 90 };
        IconButton.SetIconByKey(use, "Check"); IconButton.SetIconByKey(typed, "Edit"); IconButton.SetIconByKey(cancel, "X");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(typed); buttons.Children.Add(use); buttons.Children.Add(cancel);

        var view = System.Windows.Data.CollectionViewSource.GetDefaultView(fonts);
        string? result = null;

        void ApplyFilter()
        {
            var filter = search.Text.Trim();
            if (filter.Length == 0) view.Filter = null;
            else view.Filter = o => o is FontChoice f
                && System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(f.Name, filter,
                    System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
            if (list.SelectedItem is null && list.Items.Count > 0) list.SelectedIndex = 0;
            info.Text = $"{list.Items.Count} de {fonts.Count} tipos de letra";
            var exact = fonts.Any(f => string.Equals(f.Name, filter, StringComparison.OrdinalIgnoreCase));
            typed.Visibility = filter.Length > 0 && !exact ? Visibility.Visible : Visibility.Collapsed;
        }
        void Accept()
        {
            if (list.SelectedItem is FontChoice selected) result = selected.Name;
            else if (search.Text.Trim().Length > 0) result = search.Text.Trim();
            else return;
            window.DialogResult = true;
        }

        search.TextChanged += (_, _) => ApplyFilter();
        search.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Down) { list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1); args.Handled = true; }
            else if (args.Key == Key.Up) { list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1); args.Handled = true; }
        };
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not FontChoice selected) return;
            preview.FontFamily = selected.Family;
            list.ScrollIntoView(selected);
        };
        list.MouseDoubleClick += (_, args) =>
        {
            if (args.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(list, source) is ListBoxItem) Accept();
        };
        use.Click += (_, _) => Accept();
        typed.Click += (_, _) => { result = search.Text.Trim(); window.DialogResult = true; };
        window.Loaded += (_, _) =>
        {
            var currentChoice = fonts.FirstOrDefault(f => string.Equals(f.Name, current, StringComparison.OrdinalIgnoreCase));
            if (currentChoice is not null) { list.SelectedItem = currentChoice; list.ScrollIntoView(currentChoice); }
            info.Text = $"{list.Items.Count} de {fonts.Count} tipos de letra";
            search.Focus();
        };

        var header = new StackPanel();
        header.Children.Add(search); header.Children.Add(info);
        var footer = new StackPanel();
        footer.Children.Add(preview); footer.Children.Add(buttons);
        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(header, Dock.Top); DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(header); root.Children.Add(footer); root.Children.Add(list);
        window.Content = root;
        try { window.ShowDialog(); }
        finally { view.Filter = null; }
        return result;
    }

    private static double ParseMm(TextBox box, string name)
        => double.TryParse(box.Text, out var value) && double.IsFinite(value)
            ? value : throw new InvalidOperationException($"{name} inválido(a).");
    private (double Width, double Height, PageMargins Margins, double Gap) Paper()
    {
        var (w, h) = PaperBox.SelectedIndex switch { 1 => (297d, 420d), 2 => (148d, 210d), _ => (210d, 297d) };
        if (Landscape.IsChecked == true) (w, h) = (h, w);
        var margins = new PageMargins(
            ParseMm(MarginTopText, "Margem superior"), ParseMm(MarginRightText, "Margem direita"),
            ParseMm(MarginBottomText, "Margem inferior"), ParseMm(MarginLeftText, "Margem esquerda"));
        return (w, h, margins, ParseMm(GapText, "Espaçamento"));
    }
    private PrintBatch BuildBatch()
    {
        BatchGrid.CommitEdit(DataGridEditingUnit.Cell, true); BatchGrid.CommitEdit(DataGridEditingUnit.Row, true);
        if (basket.Any(x => x.Copies is < 1 or > 500))
            throw new InvalidOperationException("Use de 1 a 500 cópias por placa.");
        if (basket.Sum(x => x.Copies) > 2000)
            throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
        var template = BatchTemplateBox.SelectedItem as PlateTemplate ?? throw new InvalidOperationException("Salve e selecione um layout.");
        var date = SaleDate.SelectedDate ?? throw new InvalidOperationException("Escolha a data de venda.");
        var marked = basket.Where(x => x.Print).ToList();
        if (marked.Count == 0) throw new InvalidOperationException("Marque ao menos uma placa para imprimir.");
        if (marked.Any(x => x.Copies is < 1 or > 500))
            throw new InvalidOperationException("Use de 1 a 500 cópias por placa.");
        if (marked.Sum(x => x.Copies) > 2000)
            throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
        return batchService.Create(marked.Select(x => new PrintItem(x.Item, x.Copies)), template,
            DateOnly.FromDateTime(date), preserveBatchOrder ? null : store.Sectors(), OfferTitleBox.Text);
    }
    private PrintBatch BuildCurrentBatch()
    {
        BatchGrid.CommitEdit(DataGridEditingUnit.Cell, true); BatchGrid.CommitEdit(DataGridEditingUnit.Row, true);
        if (spreadsheetBatch?.ResolvedItems is { } resolved)
        {
            if (resolved.Any(x => x.Copies is < 1 or > 500))
                throw new InvalidOperationException("Use de 1 a 500 cópias por placa.");
            if (resolved.Sum(x => x.Copies) > 2000)
                throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
        }
        var batch = spreadsheetBatch ?? BuildBatch();
        if (spreadsheetBatch?.ResolvedItems is { } all)
        {
            var marked = all.Where(x => !unmarkedPlates.Contains(x.Values)).ToList();
            if (marked.Count == 0) throw new InvalidOperationException("Marque ao menos uma placa para imprimir.");
            batch = spreadsheetBatch with
            {
                CreatedAt = DateTimeOffset.Now, ResolvedItems = marked,
                OfferTitle = PlateRules.OfferTitleFor(spreadsheetBatch.Template, OfferTitleBox.Text)
            };
        }
        ValidatePlateText(batch);
        return batch;
    }

    private void ValidatePlateText(PrintBatch batch)
    {
        var elements = batch.Template.Elements.Where(x => !x.IsImage && string.IsNullOrEmpty(x.Shape)).ToList();
        foreach (var (data, _) in batch.Plates())
        {
            foreach (var element in elements)
            {
                try { renderer.Element(element, data); }
                catch (InvalidOperationException ex) when (ex.Message.Contains("não cabe", StringComparison.OrdinalIgnoreCase))
                {
                    var field = System.Text.RegularExpressions.Regex.Match(element.Text ?? "", @"\{([^{}]+)\}").Groups[1].Value;
                    throw new InvalidOperationException($"Texto não cabe na fonte mínima no campo {FriendlySpreadsheetField(field)}.");
                }
            }
        }
    }

    private async void SpreadsheetBatchClick(object sender, RoutedEventArgs e)
    {
        var path = "";
        SpreadsheetData? data = null;
        IReadOnlyList<string> headers = [];
        IReadOnlyList<SpreadsheetLine> inputLines = [];
        var resultRows = new ObservableCollection<SpreadsheetGridRow>();
        var fieldControls = new Dictionary<string, (ComboBox Column, ComboBox Format, CheckBox Required, TextBlock State, TextBlock Example, Button FormatButton)>(StringComparer.OrdinalIgnoreCase);
        var retainedMappings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        PlateTemplate? selectedTemplate = null;
        var lineIndex = 0;
        var loading = false;
        IReadOnlyDictionary<string, SpreadsheetColumnSuggestion> inferred =
            new Dictionary<string, SpreadsheetColumnSuggestion>(StringComparer.OrdinalIgnoreCase);
        var customRenderer = new PlateRenderer { ImageLoader = store.GetImage };
        var window = new Window
        {
            Owner = this,
            Title = "Impressão em lote por planilha",
            Width = Math.Min(1320, SystemParameters.WorkArea.Width),
            Height = Math.Min(860, SystemParameters.WorkArea.Height),
            MinWidth = 850,
            MinHeight = 620,
            ResizeMode = ResizeMode.CanResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var root = new DockPanel { Margin = new Thickness(12) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var fileRow = new WrapPanel();
        var chooseFile = new Button { Content = "Escolher planilha…", Margin = new Thickness(0, 0, 8, 0) };
        var reloadFile = new Button { Content = "Recarregar", Margin = new Thickness(0, 0, 8, 0) };
        IconButton.SetIconByKey(chooseFile, "Upload"); IconButton.SetIconByKey(reloadFile, "Refresh");
        var fileName = new TextBlock { Text = "Nenhuma planilha escolhida.", VerticalAlignment = VerticalAlignment.Center, MaxWidth = 600, TextTrimming = TextTrimming.CharacterEllipsis };
        fileRow.Children.Add(chooseFile);
        fileRow.Children.Add(reloadFile);
        fileRow.Children.Add(fileName);
        header.Children.Add(fileRow);

        var optionsRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var sheetLabel = new TextBlock { Text = "Aba:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        var sheets = new ComboBox { MinWidth = 150, MaxWidth = 240, Margin = new Thickness(0, 0, 14, 0) };
        var layout = new ComboBox { MinWidth = 180, MaxWidth = 280, DisplayMemberPath = "Name", ItemsSource = store.Templates(), Margin = new Thickness(0, 0, 14, 0) };
        layout.SelectedValuePath = nameof(PlateTemplate.Id);
        layout.SelectedValue = (BatchTemplateBox.SelectedItem as PlateTemplate)?.Id;
        if (layout.SelectedIndex < 0) layout.SelectedIndex = 0;
        var noHeader = new CheckBox { Content = "A primeira linha não é cabeçalho", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        optionsRow.Children.Add(sheetLabel);
        optionsRow.Children.Add(sheets);
        optionsRow.Children.Add(new TextBlock { Text = "Layout:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        optionsRow.Children.Add(layout);
        optionsRow.Children.Add(noHeader);
        header.Children.Add(optionsRow);
        var offerRow = new WrapPanel();
        var offerTitle = new TextBox { Width = 300, MaxLength = OfferTitleBox.MaxLength, Text = OfferTitleBox.Text };
        ToolTipService.SetShowOnDisabled(offerTitle, true);
        var conflictWarning = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        offerRow.Children.Add(new Label { Content = "Tipo de oferta/promoção (opcional)", Target = offerTitle });
        offerRow.Children.Add(offerTitle);
        offerRow.Children.Add(conflictWarning);
        header.Children.Add(offerRow);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var footer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var copiesRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        var copiesMode = new ComboBox { Width = 150, ItemsSource = new[] { "1 para todas", "N para todas", "Usar coluna…" }, SelectedIndex = 0, Margin = new Thickness(0, 0, 8, 0) };
        var copiesNumber = new TextBox { Width = 55, Text = "1", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 8, 0) };
        var copiesColumn = new ComboBox { Width = 180, Visibility = Visibility.Collapsed, IsEnabled = false };
        var emptyPolicy = new ComboBox { Width = 210, ItemsSource = new[] { "Ignorar linha com campo vazio", "Imprimir campos em branco" }, SelectedIndex = 0, Margin = new Thickness(14, 0, 8, 0) };
        var remember = new CheckBox { Content = "Lembrar para este layout", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        var forget = new Button { Content = "Esquecer mapeamento deste layout", Margin = new Thickness(0, 0, 8, 0) };
        IconButton.SetIconByKey(forget, "X");
        copiesRow.Children.Add(new TextBlock { Text = "Cópias:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        copiesRow.Children.Add(copiesMode);
        copiesRow.Children.Add(copiesNumber);
        copiesRow.Children.Add(copiesColumn);
        copiesRow.Children.Add(new TextBlock { Text = "Campo vazio:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0) });
        copiesRow.Children.Add(emptyPolicy);
        copiesRow.Children.Add(remember);
        copiesRow.Children.Add(forget);
        footer.Children.Add(copiesRow);

        var footerButtons = new DockPanel();
        var summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Text = "Confira se cada campo está com a coluna certa." };
        var create = new Button { Content = "Imprimir 0 placas (0 ignoradas)", Style = (Style)FindResource("PrimaryButton"), IsEnabled = false, Margin = new Thickness(8, 0, 0, 0) };
        var close = new Button { Content = "Fechar", IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
        IconButton.SetIconByKey(create, "Printer"); IconButton.SetIconByKey(close, "X");
        DockPanel.SetDock(create, Dock.Right);
        DockPanel.SetDock(close, Dock.Right);
        footerButtons.Children.Add(create);
        footerButtons.Children.Add(close);
        footerButtons.Children.Add(summary);
        footer.Children.Add(footerButtons);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.15, GridUnitType.Star), MinHeight = 250 });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 170 });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42, GridUnitType.Star), MinWidth = 300 });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star), MinWidth = 360 });

        var previewPanel = new DockPanel { Margin = new Thickness(0, 0, 8, 8) };
        var previewTitle = new TextBlock { Text = "Prévia da placa", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(previewTitle, Dock.Top);
        previewPanel.Children.Add(previewTitle);
        var zoomRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
        var zoomOut = new Button { Width = 28, Padding = new Thickness(2), ToolTip = "Diminuir zoom", Margin = new Thickness(0, 0, 4, 0) };
        var zoomSlider = new Slider { Minimum = 50, Maximum = 200, Value = 100, Width = 100, TickFrequency = 10, IsSnapToTickEnabled = false, VerticalAlignment = VerticalAlignment.Center };
        var zoomText = new TextBlock { Text = "100%", Width = 42, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var zoomIn = new Button { Width = 28, Padding = new Thickness(2), ToolTip = "Aumentar zoom", Margin = new Thickness(4, 0, 4, 0) };
        var zoomFit = new Button { Content = "Ajustar", Width = 58, Padding = new Thickness(3), ToolTip = "Restaurar o zoom padrão" };
        IconButton.SetIconByKey(zoomOut, "Minus"); IconButton.SetIconByKey(zoomIn, "Plus");
        IconButton.SetIconByKey(zoomFit, "Fit");
        AutomationProperties.SetName(zoomOut, "Diminuir zoom");
        AutomationProperties.SetName(zoomIn, "Aumentar zoom");
        zoomRow.Children.Add(new TextBlock { Text = "Zoom:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        zoomRow.Children.Add(zoomOut);
        zoomRow.Children.Add(zoomSlider);
        zoomRow.Children.Add(zoomText);
        zoomRow.Children.Add(zoomIn);
        zoomRow.Children.Add(zoomFit);
        DockPanel.SetDock(zoomRow, Dock.Top);
        previewPanel.Children.Add(zoomRow);
        var previewViewbox = new Viewbox { Stretch = Stretch.Uniform, Child = new Grid() };
        var previewHost = new Border
        {
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            Background = (Brush)FindResource("SurfaceBrush"),
            Child = previewViewbox
        };
        var previewCanvasHost = (Grid)previewViewbox.Child;
        var previewScroll = new ScrollViewer
        {
            Content = previewHost,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            CanContentScroll = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        Action updatePreviewViewport = () => { };
        previewPanel.SizeChanged += (_, _) => updatePreviewViewport();
        zoomSlider.ValueChanged += (_, _) =>
        {
            zoomText.Text = $"{zoomSlider.Value:0}%";
            updatePreviewViewport();
        };
        zoomOut.Click += (_, _) => zoomSlider.Value = Math.Max(zoomSlider.Minimum, zoomSlider.Value - 10);
        zoomIn.Click += (_, _) => zoomSlider.Value = Math.Min(zoomSlider.Maximum, zoomSlider.Value + 10);
        zoomFit.Click += (_, _) => zoomSlider.Value = 100;
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        var previousLine = new Button { ToolTip = "Linha anterior" };
        var nextLine = new Button { ToolTip = "Próxima linha" };
        IconButton.SetIconByKey(previousLine, "ArrowLeft"); IconButton.SetIconByKey(nextLine, "ArrowRight");
        AutomationProperties.SetName(previousLine, "Linha anterior");
        AutomationProperties.SetName(nextLine, "Próxima linha");
        var lineLabel = new TextBlock { Text = "Linha 0 de 0", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
        navigation.Children.Add(previousLine); navigation.Children.Add(lineLabel); navigation.Children.Add(nextLine);
        DockPanel.SetDock(navigation, Dock.Bottom);
        previewPanel.Children.Add(navigation);
        previewPanel.Children.Add(previewScroll);
        Grid.SetRow(previewPanel, 0); Grid.SetColumn(previewPanel, 0);
        content.Children.Add(previewPanel);

        var mappingPanel = new DockPanel { Margin = new Thickness(8, 0, 0, 8) };
        var mappingHeading = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        mappingHeading.Children.Add(new TextBlock { Text = "O que vai em cada campo", FontWeight = FontWeights.SemiBold });
        mappingHeading.Children.Add(new TextBlock { Text = "Confira se cada campo está com a coluna certa.", Foreground = (Brush)FindResource("TextSecondaryBrush"), FontSize = 11 });
        DockPanel.SetDock(mappingHeading, Dock.Top);
        mappingPanel.Children.Add(mappingHeading);
        var mappingItems = new StackPanel();
        var mappingScroll = new ScrollViewer { Content = mappingItems, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        mappingPanel.Children.Add(mappingScroll);
        Grid.SetRow(mappingPanel, 0); Grid.SetColumn(mappingPanel, 1);
        content.Children.Add(mappingPanel);

        var linesGrid = new DataGrid
        {
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            IsReadOnly = false,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            ItemsSource = resultRows,
            Margin = new Thickness(0, 0, 0, 0)
        };
        linesGrid.Columns.Add(new DataGridCheckBoxColumn { Header = "Usar", Binding = new System.Windows.Data.Binding(nameof(SpreadsheetGridRow.Selected)) { Mode = System.Windows.Data.BindingMode.TwoWay }, Width = 48 });
        linesGrid.Columns.Add(new DataGridTextColumn { Header = "Linha", Binding = new System.Windows.Data.Binding(nameof(SpreadsheetGridRow.SourceRow)), IsReadOnly = true, Width = 60 });
        var mappedValueColumns = new Dictionary<string, DataGridTextColumn>(StringComparer.OrdinalIgnoreCase);
        linesGrid.Columns.Add(new DataGridTextColumn { Header = "Cópias", Binding = new System.Windows.Data.Binding(nameof(SpreadsheetGridRow.Copies)), IsReadOnly = true, Width = 65 });
        linesGrid.Columns.Add(new DataGridTextColumn { Header = "Status", Binding = new System.Windows.Data.Binding(nameof(SpreadsheetGridRow.Status)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 180 });
        Grid.SetRow(linesGrid, 1); Grid.SetColumnSpan(linesGrid, 2);
        content.Children.Add(linesGrid);
        root.Children.Add(content);

        List<string> activeFields = [];
        Action recompute = () => { };
        Action calculatePreview = () => { };
        var previewGeneration = 0;
        var mappingDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        mappingDebounce.Tick += (_, _) =>
        {
            mappingDebounce.Stop();
            calculatePreview();
        };
        recompute = () =>
        {
            previewGeneration++;
            create.IsEnabled = false;
            mappingDebounce.Stop();
            mappingDebounce.Start();
        };
        Action buildFieldControls = () => { };
        Action renderCurrentLine = () => { };

        static int SelectedColumn(ComboBox combo) => combo.SelectedIndex > 0 ? combo.SelectedIndex - 1 : -1;
        buildFieldControls = () =>
        {
            if (data is null || layout.SelectedItem is not PlateTemplate template) return;
            selectedTemplate = template;
            activeFields = SpreadsheetMapper.FieldsFor(template);
            var remembered = store.ColumnMap(template.Id);
            inferred = SpreadsheetMapper.SuggestMappings(headers, inputLines.Take(50).ToList(), activeFields, remembered?.Columns);
            fieldControls.Clear();
            mappingItems.Children.Clear();
            mappedValueColumns.Clear();
            while (linesGrid.Columns.Count > 4) linesGrid.Columns.RemoveAt(2);
            foreach (var field in activeFields)
            {
                var column = new DataGridTextColumn
                {
                    Header = FriendlySpreadsheetField(field),
                    Binding = new System.Windows.Data.Binding($"Resolved.Values[{field}]"),
                    IsReadOnly = true,
                    Width = 130
                };
                linesGrid.Columns.Insert(linesGrid.Columns.Count - 2, column);
                mappedValueColumns[field] = column;
            }
            var columnChoices = new[] { "(não usar)" }.Concat(headers).ToList();
            foreach (var field in activeFields)
            {
                var rowPanel = new DockPanel { Margin = new Thickness(0, 2, 6, 5), LastChildFill = true };
                var state = new TextBlock { Text = "⚠ Sem coluna", ToolTip = "Sem coluna vinculada", Width = 105, VerticalAlignment = VerticalAlignment.Top, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
                DockPanel.SetDock(state, Dock.Left);
                rowPanel.Children.Add(state);
                var column = new ComboBox
                {
                    ItemsSource = columnChoices,
                    MinWidth = 140,
                    Margin = new Thickness(4, 0, 4, 0),
                    ToolTip = $"Selecione manualmente a coluna da planilha para {FriendlySpreadsheetField(field)}."
                };
                var hasSuggestion = inferred.TryGetValue(field, out var suggestion);
                var hasRetainedMapping = retainedMappings.TryGetValue(field, out var retainedHeader);
                var retainedIndex = hasRetainedMapping && retainedHeader is not null
                    ? headers.ToList().FindIndex(header => SpreadsheetMapper.NormalizeHeader(header) == retainedHeader)
                    : -1;
                if (hasRetainedMapping) column.SelectedIndex = retainedIndex >= 0 ? retainedIndex + 1 : 0;
                else if (hasSuggestion) column.SelectedIndex = suggestion!.ColumnIndex + 1;
                else column.SelectedIndex = 0;
                var columnPicker = new StackPanel();
                columnPicker.Children.Add(new TextBlock
                {
                    Text = "Coluna da planilha",
                    FontSize = 11,
                    Foreground = (Brush)FindResource("TextSecondaryBrush"),
                    Margin = new Thickness(4, 0, 4, 1)
                });
                columnPicker.Children.Add(column);
                DockPanel.SetDock(columnPicker, Dock.Top);
                rowPanel.Children.Add(columnPicker);
                var format = new ComboBox { ItemsSource = new[] { "Automático", "Texto", "Número", "Moeda (R$)", "Data" }, SelectedIndex = 0, Visibility = Visibility.Collapsed };
                var formatButton = new Button { Content = "formato…", Padding = new Thickness(4, 1, 4, 1), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4, 2, 4, 2), ToolTip = "Alterar formato detectado" };
                IconButton.SetIconByKey(formatButton, "Settings");
                formatButton.ContextMenu = new ContextMenu();
                foreach (var choice in new[] { "Automático", "Texto", "Número", "Moeda (R$)", "Data" })
                {
                    var menuItem = new MenuItem { Header = choice };
                    menuItem.Click += (_, _) => { format.SelectedIndex = Array.IndexOf(new[] { "Automático", "Texto", "Número", "Moeda (R$)", "Data" }, choice); recompute(); };
                    formatButton.ContextMenu.Items.Add(menuItem);
                }
                formatButton.Click += (_, _) => formatButton.ContextMenu.IsOpen = true;
                var required = new CheckBox { Content = "Obrigatório", IsChecked = field.Equals("preco", StringComparison.OrdinalIgnoreCase), Margin = new Thickness(4, 2, 4, 2) };
                var example = new TextBlock { Text = "Exemplo: —", Foreground = (Brush)FindResource("TextSecondaryBrush"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 2, 4, 2), ToolTip = "Exemplo da linha atual no formato final" };
                var label = new TextBlock { Text = FriendlySpreadsheetField(field), FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 1, 4, 1) };
                var details = new StackPanel();
                details.Children.Add(label);
                details.Children.Add(example);
                details.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { required, formatButton } });
                details.Children.Add(format);
                rowPanel.Children.Add(details);
                mappingItems.Children.Add(rowPanel);
                fieldControls[field] = (column, format, required, state, example, formatButton);
                column.SelectionChanged += (_, _) => recompute();
                format.SelectionChanged += (_, _) => recompute();
                required.Checked += (_, _) => recompute();
                required.Unchecked += (_, _) => recompute();
                label.ToolTip = !hasSuggestion ? "Escolha a coluna da planilha que contém este campo." : $"Sugestão: {suggestion!.Reason}";
            }
            copiesColumn.ItemsSource = columnChoices;
            copiesColumn.SelectedIndex = 0;
            if (remembered is not null)
            {
                copiesMode.SelectedIndex = remembered.CopiesMode switch { "Fixed" => 1, "Column" => 2, _ => 0 };
                copiesNumber.Text = remembered.CopiesValue.ToString(CultureInfo.InvariantCulture);
                var rememberedCopyColumn = headers.ToList().FindIndex(h => SpreadsheetMapper.NormalizeHeader(h) == remembered.CopiesColumn);
                if (rememberedCopyColumn >= 0) copiesColumn.SelectedIndex = rememberedCopyColumn + 1;
                emptyPolicy.SelectedIndex = remembered.EmptyFieldPolicy == nameof(EmptyFieldPolicy.PrintBlank) ? 1 : 0;
            }
            recompute();
        };

        void SetFieldStatus(string field, string glyph, string explanation, string exampleText)
        {
            if (!fieldControls.TryGetValue(field, out var controls)) return;
            var label = glyph switch
            {
                "✔" => "Válido",
                "⚠" when explanation.Contains("Sem coluna", StringComparison.OrdinalIgnoreCase) => "Sem coluna",
                "⚠" => "Verificar",
                "✖" => "Erro",
                _ => "Estado"
            };
            controls.State.Text = $"{glyph} {label}";
            controls.State.ToolTip = explanation;
            controls.Example.Text = string.IsNullOrWhiteSpace(exampleText) ? "Exemplo: —" : $"Exemplo: {exampleText}";
        }

        updatePreviewViewport = () =>
        {
            if (selectedTemplate is null || previewPanel.ActualWidth <= 0 || previewPanel.ActualHeight <= 0) return;
            var availableWidth = Math.Max(0, previewPanel.ActualWidth - 24);
            var availableHeight = Math.Max(0, previewPanel.ActualHeight - previewTitle.ActualHeight - zoomRow.ActualHeight - navigation.ActualHeight - 32);
            var plateWidth = PlateRenderer.Dip(selectedTemplate.WidthMm);
            var plateHeight = PlateRenderer.Dip(selectedTemplate.HeightMm);
            var fitScale = Math.Min(availableWidth / plateWidth, availableHeight / (plateHeight / 2)) * .9;
            if (fitScale <= 0) return;
            var zoomScale = fitScale * zoomSlider.Value / 100;
            var viewportWidth = plateWidth * fitScale;
            var viewportHeight = plateHeight * fitScale / 2;
            previewViewbox.Width = plateWidth * zoomScale;
            previewViewbox.Height = plateHeight * zoomScale;
            previewHost.Width = previewViewbox.Width + previewHost.BorderThickness.Left + previewHost.BorderThickness.Right;
            previewHost.Height = previewViewbox.Height + previewHost.BorderThickness.Top + previewHost.BorderThickness.Bottom;
            previewScroll.Width = viewportWidth + SystemParameters.VerticalScrollBarWidth + 2;
            previewScroll.Height = viewportHeight + SystemParameters.HorizontalScrollBarHeight + 2;
        };

        renderCurrentLine = () =>
        {
            previewCanvasHost.Children.Clear();
            if (selectedTemplate is null || inputLines.Count == 0)
            {
                lineLabel.Text = "Linha 0 de 0";
                return;
            }
            updatePreviewViewport();
            lineIndex = Math.Clamp(lineIndex, 0, inputLines.Count - 1);
            var line = inputLines[lineIndex];
            lineLabel.Text = $"Linha {lineIndex + 1} de {inputLines.Count} (planilha: {line.SourceRow})";
            previousLine.IsEnabled = lineIndex > 0;
            nextLine.IsEnabled = lineIndex < inputLines.Count - 1;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (field, controls) in fieldControls)
            {
                var columnIndex = SelectedColumn(controls.Column);
                var raw = columnIndex >= 0 && columnIndex < line.Cells.Count ? line.Cells[columnIndex] : null;
                var selectedFormat = (SpreadsheetFieldFormat)Math.Max(0, controls.Format.SelectedIndex);
                values[field] = columnIndex >= 0 ? SpreadsheetMapper.FormatExample(field, raw, selectedFormat) : "";
                var rawText = SpreadsheetMapper.CellText(raw);
                var example = rawText.Length > 0 && values[field] != rawText ? $"{rawText} → {values[field]}" : values[field];
                controls.Example.Text = string.IsNullOrWhiteSpace(example) ? "Exemplo: —" : $"Exemplo: {example}";
            }
            var dataPlate = new BatchFields(selectedTemplate, DateTimeOffset.Now, offerTitle.Text.Trim()).ForRow(values);
            try
            {
                PlateRules.ValidateTemplate(selectedTemplate);
                var canvas = new Canvas
                {
                    Width = PlateRenderer.Dip(selectedTemplate.WidthMm),
                    Height = PlateRenderer.Dip(selectedTemplate.HeightMm),
                    Background = (Brush)new BrushConverter().ConvertFromString(selectedTemplate.Background)!
                };
                foreach (var element in selectedTemplate.Elements.OrderByDescending(x => x.IsImage))
                {
                    var child = customRenderer.Element(element, dataPlate);
                    if (child is null) continue;
                    var field = System.Text.RegularExpressions.Regex.Match(element.Text ?? "", @"\{([^{}]+)\}").Groups[1].Value;
                    if (fieldControls.TryGetValue(field, out var control))
                    {
                        child.Cursor = Cursors.Hand;
                        child.ToolTip = FriendlySpreadsheetField(field);
                        child.MouseLeftButtonUp += (_, args) =>
                        {
                            control.Column.Focus();
                            control.Column.IsDropDownOpen = true;
                            args.Handled = true;
                        };
                    }
                    Canvas.SetLeft(child, PlateRenderer.Dip(element.X));
                    Canvas.SetTop(child, PlateRenderer.Dip(element.Y));
                    canvas.Children.Add(child);
                }
                previewCanvasHost.Children.Add(canvas);
                previewTitle.Text = "Prévia da placa";
            }
            catch (InvalidOperationException ex)
            {
                previewTitle.Text = ex.Message.Contains("Texto não cabe", StringComparison.OrdinalIgnoreCase)
                    ? "⚠ Texto não cabe na fonte mínima; confira o campo e a linha na tabela."
                    : $"⚠ {ex.Message}";
            }
        };

        calculatePreview = async () =>
        {
            if (loading || data is null || selectedTemplate is null || fieldControls.Count == 0) return;
            var hadRows = resultRows.Count > 0;
            var selectedSourceRows = resultRows.Where(x => x.Selected).Select(x => x.SourceRow).ToHashSet();
            var mappings = fieldControls.Select(pair => new SpreadsheetMapping(
                pair.Key,
                SelectedColumn(pair.Value.Column) is var index && index >= 0 ? index : null,
                (SpreadsheetFieldFormat)Math.Max(0, pair.Value.Format.SelectedIndex),
                pair.Value.Required.IsChecked == true)).ToList();
            var copiesModeValue = copiesMode.SelectedIndex;
            var fixedCopies = int.TryParse(copiesNumber.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCopies) ? parsedCopies : 0;
            var copyIndex = SelectedColumn(copiesColumn);
            var copyMode = copiesModeValue switch
            {
                1 => SpreadsheetCopiesMode.Fixed,
                2 => SpreadsheetCopiesMode.Column,
                _ => SpreadsheetCopiesMode.OneForAll
            };
            var emptyPolicyValue = emptyPolicy.SelectedIndex == 1 ? EmptyFieldPolicy.PrintBlank : EmptyFieldPolicy.IgnoreLine;
            SpreadsheetResolveSummary summaryResult;
            var generation = previewGeneration;
            var templateSnapshot = selectedTemplate;
            var batchFields = new BatchFields(templateSnapshot, DateTimeOffset.Now, offerTitle.Text.Trim());
            var linesSnapshot = inputLines.ToList();
            try
            {
                summaryResult = await Task.Run(() =>
                {
                    return SpreadsheetMapper.ResolveLines(linesSnapshot, mappings,
                        new SpreadsheetResolveOptions(copyMode, fixedCopies, copyIndex >= 0 ? copyIndex : null, emptyPolicyValue),
                        row =>
                        {
                            var plateData = batchFields.ForRow(row.Values);
                            foreach (var element in templateSnapshot.Elements.Where(x => !x.IsImage && string.IsNullOrEmpty(x.Shape)))
                            {
                                var text = PlateRules.Resolve(element.Text, plateData);
                                if (!PlateRules.TextFitsInElement(element, text))
                                {
                                    var field = System.Text.RegularExpressions.Regex.Match(element.Text ?? "", @"\{([^{}]+)\}").Groups[1].Value;
                                    return [new SpreadsheetIssue(row.SourceRow, field, $"Texto não cabe no campo {FriendlySpreadsheetField(field)}.")];
                                }
                            }
                            return [];
                        });
                });
            }
            catch (InvalidOperationException ex)
            {
                summary.Text = ex.Message;
                create.IsEnabled = false;
                return;
            }
            if (generation != previewGeneration) return;

            var newRows = new List<SpreadsheetGridRow>();
            foreach (var row in summaryResult.Rows)
            {
                var issues = row.Issues.ToList();
                var transformed = row with
                {
                    Issues = issues,
                    Selected = row.Selected && issues.All(issue => issue.IsWarning),
                    Status = issues.Count == 0 ? "Pronta" : string.Join("; ", issues.Select(x => x.Message).Distinct())
                };
                var gridRow = new SpreadsheetGridRow(transformed);
                gridRow.Selected = (hadRows ? selectedSourceRows.Contains(row.SourceRow) : transformed.Selected)
                    && transformed.IsValid;
                newRows.Add(gridRow);
                foreach (var field in activeFields)
                {
                    var fieldIssues = issues.Where(x => x.Field.Equals(field, StringComparison.OrdinalIgnoreCase)).ToList();
                    var control = fieldControls[field];
                    var glyph = control.Column.SelectedIndex == 0 ? "⚠"
                        : fieldIssues.Any(issue => !issue.IsWarning) ? "✖"
                        : fieldIssues.Count > 0 ? "⚠" : "✔";
                    var explanation = glyph switch
                    {
                        "✖" => fieldIssues.First(issue => !issue.IsWarning).Message,
                        "⚠" when control.Column.SelectedIndex == 0 => "Sem coluna vinculada; confira o vínculo.",
                        "⚠" => fieldIssues.FirstOrDefault()?.Message ?? "Confira o vínculo.",
                        _ => "Válido em todas as linhas."
                    };
                    var sampleRaw = lineIndex < inputLines.Count && SelectedColumn(control.Column) is var col && col >= 0 && col < inputLines[lineIndex].Cells.Count
                        ? inputLines[lineIndex].Cells[col] : null;
                    var formatted = SpreadsheetMapper.FormatExample(field, sampleRaw, (SpreadsheetFieldFormat)Math.Max(0, control.Format.SelectedIndex));
                    var rawText = SpreadsheetMapper.CellText(sampleRaw);
                    var example = rawText.Length > 0 && formatted != rawText ? $"{rawText} → {formatted}" : formatted;
                    SetFieldStatus(field, glyph, explanation, example);
                }
            }
            loading = true;
            resultRows.Clear();
            foreach (var row in newRows) resultRows.Add(row);
            loading = false;
            if (remember.IsChecked == true) SaveRememberedMap();
            var selectedRows = resultRows.Where(x => x.Selected && x.IsValid).ToList();
            var readyPlates = selectedRows.Sum(x => x.Copies);
            var ignored = resultRows.Count - selectedRows.Count;
            var cut = resultRows.Count(x => x.Status.Contains("não cabe", StringComparison.OrdinalIgnoreCase));
            summary.Text = $"{readyPlates} placas prontas, {ignored} ignoradas, {cut} textos cortados.";
            create.Content = $"Imprimir {readyPlates} placas ({ignored} ignoradas)";
            create.IsEnabled = readyPlates is > 0 and <= 2000
                && !resultRows.Any(row => row.Selected && row.Status.Contains("não cabe", StringComparison.OrdinalIgnoreCase));
            renderCurrentLine();
        };

        void LoadCurrentSheet(int sheetIndex)
        {
            if (data is null || sheetIndex < 0 || sheetIndex >= data.Sheets.Count) return;
            loading = true;
            var sheet = data.Sheets[sheetIndex];
            headers = noHeader.IsChecked == true
                ? SpreadsheetReader.GenericHeadersFor(sheet.Rows)
                : SpreadsheetReader.HeadersFor(sheet.Rows, 0);
            var firstDataRow = noHeader.IsChecked == true ? 0 : 1;
            inputLines = sheet.Rows.Select((cells, index) => (cells, index))
                .Where(item => item.index >= firstDataRow && item.cells.Any(value => !string.IsNullOrWhiteSpace(SpreadsheetMapper.CellText(value))))
                .Select(item => new SpreadsheetLine(item.index + 1, item.cells)).ToList();
            lineIndex = 0;
            loading = false;
            buildFieldControls();
        }

        async Task LoadFile(string selectedPath)
        {
            var sameFile = string.Equals(path, selectedPath, StringComparison.OrdinalIgnoreCase);
            if (sameFile)
            {
                retainedMappings.Clear();
                foreach (var (field, control) in fieldControls)
                {
                    var index = SelectedColumn(control.Column);
                    retainedMappings[field] = index >= 0 && index < headers.Count
                        ? SpreadsheetMapper.NormalizeHeader(headers[index])
                        : null;
                }
            }
            else
            {
                resultRows.Clear();
                retainedMappings.Clear();
            }
            loading = true;
            fileName.Text = selectedPath;
            try
            {
                var reader = new SpreadsheetReader();
                data = await Task.Run(() => Path.GetExtension(selectedPath).Equals(".csv", StringComparison.OrdinalIgnoreCase)
                    ? reader.ReadCsv(selectedPath, CancellationToken.None, 0)
                    : reader.Read(selectedPath, CancellationToken.None, 0, 0));
                path = selectedPath;
                sheets.ItemsSource = data.Sheets.Select(x => x.Name).ToList();
                sheetLabel.Visibility = data.Sheets.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                sheets.Visibility = data.Sheets.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                sheets.SelectedIndex = 0;
                LoadCurrentSheet(0);
            }
            catch (Exception ex)
            {
                App.Log(new InvalidOperationException($"Falha ao carregar planilha ({ex.GetType().Name})."));
                MessageBox.Show(window, ex.Message, "Não foi possível ler a planilha", MessageBoxButton.OK, MessageBoxImage.Warning);
                data = null;
                path = "";
            }
            finally { loading = false; }
        }

        chooseFile.Click += async (_, _) =>
        {
            var choose = new OpenFileDialog { Title = "Escolher planilha", Filter = "Planilhas|*.xlsx;*.xls;*.csv" };
            if (choose.ShowDialog(window) == true) await LoadFile(choose.FileName);
        };
        reloadFile.Click += async (_, _) => { if (!string.IsNullOrWhiteSpace(path)) await LoadFile(path); };
        sheets.SelectionChanged += (_, _) => { if (!loading) LoadCurrentSheet(sheets.SelectedIndex); };
        noHeader.Checked += (_, _) => { if (!loading) LoadCurrentSheet(sheets.SelectedIndex < 0 ? 0 : sheets.SelectedIndex); };
        noHeader.Unchecked += (_, _) => { if (!loading) LoadCurrentSheet(sheets.SelectedIndex < 0 ? 0 : sheets.SelectedIndex); };
        layout.SelectionChanged += (_, _) =>
        {
            selectedTemplate = layout.SelectedItem as PlateTemplate;
            ConfigureOfferTitle(offerTitle, conflictWarning, selectedTemplate);
            if (data is not null) buildFieldControls();
        };
        offerTitle.TextChanged += (_, _) =>
        {
            previewCanvasHost.Children.Clear();
            recompute();
        };
        copiesMode.SelectionChanged += (_, _) =>
        {
            copiesNumber.Visibility = copiesMode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            copiesColumn.Visibility = copiesMode.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            recompute();
        };
        copiesNumber.TextChanged += (_, _) => recompute();
        copiesColumn.SelectionChanged += (_, _) => recompute();
        emptyPolicy.SelectionChanged += (_, _) => recompute();
        remember.Checked += (_, _) =>
        {
            if (selectedTemplate is not null) SaveRememberedMap();
        };
        forget.Click += (_, _) =>
        {
            if (selectedTemplate is null) return;
            store.DeleteColumnMap(selectedTemplate.Id);
            remember.IsChecked = false;
            MessageBox.Show(window, "Mapeamento lembrado removido para este layout.", "Mapeamento", MessageBoxButton.OK, MessageBoxImage.Information);
        };
        previousLine.Click += (_, _) => { lineIndex = Math.Max(0, lineIndex - 1); renderCurrentLine(); };
        nextLine.Click += (_, _) => { lineIndex = Math.Min(inputLines.Count - 1, lineIndex + 1); renderCurrentLine(); };
        linesGrid.SelectionChanged += (_, _) =>
        {
            if (linesGrid.SelectedItem is SpreadsheetGridRow row)
            {
                var found = inputLines.ToList().FindIndex(x => x.SourceRow == row.SourceRow);
                if (found >= 0) { lineIndex = found; renderCurrentLine(); }
            }
        };
        linesGrid.CellEditEnding += (_, _) => Dispatcher.BeginInvoke(new Action(recompute));
        create.Click += (_, _) =>
        {
            try
            {
                if (selectedTemplate is null) throw new InvalidOperationException("Selecione um layout.");
                var sectorMapped = fieldControls.TryGetValue("setor", out var sectorControl)
                    && SelectedColumn(sectorControl.Column) >= 0;
                var selected = resultRows.Where(x => x.Selected && x.IsValid).Select(x =>
                    new SpreadsheetPlateRow(x.SourceRow, x.Resolved.Values, x.Copies, [],
                        x.Resolved.Values.TryGetValue("setor", out var sector) ? sector : null,
                        sectorMapped)).ToList();
                if (selected.Count == 0) throw new InvalidOperationException("Selecione ao menos uma linha válida.");
                if (selected.Sum(x => x.Copies) > 2000) throw new InvalidOperationException("O lote pode conter no máximo 2.000 placas.");
                var batch = batchService.CreateSpreadsheet(selected, selectedTemplate, SaleDate.SelectedDate is { } date
                    ? DateOnly.FromDateTime(date) : DateOnly.FromDateTime(DateTime.Today),
                    store.Sectors(), sectorMapped, offerTitle.Text);
                var fields = new BatchFields(batch.Template, batch.CreatedAt, batch.OfferTitle);
                foreach (var row in resultRows.Where(x => x.Selected && x.IsValid))
                {
                    try { customRenderer.Plate(batch.Template, fields.ForRow(row.Resolved.Values)); }
                    catch (InvalidOperationException ex) when (ex.Message.Contains("não cabe", StringComparison.OrdinalIgnoreCase))
                    {
                        row.Selected = false;
                        row.StatusOverride = "Texto não cabe na fonte mínima; revise o layout ou os dados desta linha.";
                        var selectedNow = resultRows.Where(x => x.Selected && x.IsValid).ToList();
                        var remaining = selectedNow.Sum(x => x.Copies);
                        var cutCount = resultRows.Count(x => x.Status.Contains("não cabe", StringComparison.OrdinalIgnoreCase));
                        summary.Text = $"{remaining} placas prontas, {resultRows.Count - selectedNow.Count} ignoradas, {cutCount} textos cortados.";
                        create.Content = $"Imprimir {remaining} placas ({resultRows.Count - selectedNow.Count} ignoradas)";
                        create.IsEnabled = false;
                        return;
                    }
                }
                if (remember.IsChecked == true) SaveRememberedMap();
                spreadsheetBatch = batch;
                unmarkedPlates.Clear();
                SelectBatchSnapshot(batch.Template);
                OfferTitleBox.Text = batch.OfferTitle ?? "";
                basket.Clear();
                RefreshBatchGrid();
                InvalidatePreview();
                Status.Text = $"{batch.ResolvedItems!.Sum(x => x.Copies)} placas da planilha adicionadas ao lote.";
                window.DialogResult = true;
            }
            catch (Exception ex)
            {
                App.Log(ex);
                MessageBox.Show(window, ex.Message, "Confira as placas", MessageBoxButton.OK, MessageBoxImage.Warning);
                recompute();
            }
        };
        void SaveRememberedMap()
        {
            if (selectedTemplate is null) return;
            var pairs = fieldControls.Select(pair =>
            {
                var index = SelectedColumn(pair.Value.Column);
                return index >= 0 && index < headers.Count
                    ? new LayoutColumnPair(SpreadsheetMapper.NormalizeHeader(headers[index]), pair.Key)
                    : null;
            }).Where(x => x is not null).Cast<LayoutColumnPair>().ToList();
            var mode = copiesMode.SelectedIndex switch { 1 => nameof(SpreadsheetCopiesMode.Fixed), 2 => nameof(SpreadsheetCopiesMode.Column), _ => nameof(SpreadsheetCopiesMode.OneForAll) };
            var copyIndex = SelectedColumn(copiesColumn);
            var copyHeader = copyIndex >= 0 && copyIndex < headers.Count ? SpreadsheetMapper.NormalizeHeader(headers[copyIndex]) : null;
            var value = int.TryParse(copiesNumber.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 1;
            store.SaveColumnMap(new LayoutColumnMap(selectedTemplate.Id, pairs, mode, value, copyHeader,
                emptyPolicy.SelectedIndex == 1 ? nameof(EmptyFieldPolicy.PrintBlank) : nameof(EmptyFieldPolicy.IgnoreLine)));
        }

        window.Content = root;
        selectedTemplate = layout.SelectedItem as PlateTemplate;
        ConfigureOfferTitle(offerTitle, conflictWarning, selectedTemplate);
        var result = window.ShowDialog();
        if (result == true) PrintClick(this, new RoutedEventArgs());
    }

    private static string FriendlySpreadsheetField(string field)
    {
        if (string.IsNullOrWhiteSpace(field)) return "Texto fixo";
        return field.ToLowerInvariant() switch
        {
            "descricao" => "Nome do produto",
            "preco" => "Preço",
            "preco_normal" => "Preço normal",
            "validade" => "Validade",
            "inicio" => "Início",
            "codigo" => "Código",
            "condicao" => "Condição",
            "quantidade" => "Quantidade",
            "subdescricao" => "Subdescrição",
            "titulo_oferta" => "Tipo de oferta/promoção",
            "data_impressao" => "Data de impressão",
            "hora_impressao" => "Hora de impressão",
            "familia" => "Família",
            "descricao_familia" => "Descrição da família",
            "setor" => "Setor",
            "inicio_curto" => "Início (curto)",
            "validade_curta" => "Validade (curta)",
            _ => field
        };
    }
    private void InvalidatePreview() { currentBatch = null; DocumentPreview.Document = null; }
    private void GenerateClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var batch = BuildCurrentBatch(); var paper = Paper();
        var document = renderer.Document(batch, paper.Width, paper.Height, paper.Margins, paper.Gap, CutMarks.IsChecked == true);
        currentBatch = batch; DocumentPreview.Document = document;
        Status.Text = "Prévia gerada. A impressão usa o layout e os dados atuais do lote.";
    });
    private void PrintClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var batch = BuildCurrentBatch();
        var paper = Paper();
        var dialog = new PrintDialog();
        dialog.PrintTicket.PageMediaSize = new PageMediaSize(PlateRenderer.Dip(paper.Width), PlateRenderer.Dip(paper.Height));
        dialog.PrintTicket.PageOrientation = PageOrientation.Portrait;
        dialog.PrintTicket.CopyCount = 1;
        if (dialog.ShowDialog() != true) return;
        var capabilities = dialog.PrintQueue.GetPrintCapabilities(dialog.PrintTicket);
        var area = capabilities.PageImageableArea;
        var chosen = dialog.PrintTicket.PageMediaSize;
        var width = (chosen?.Width ?? PlateRenderer.Dip(paper.Width));
        var height = (chosen?.Height ?? PlateRenderer.Dip(paper.Height));
        if (dialog.PrintTicket.PageOrientation is PageOrientation.Landscape or PageOrientation.ReverseLandscape)
            (width, height) = (height, width);
        static double Mm(double dip) => Math.Max(0, dip) * 25.4 / 96;
        var margins = new PageMargins(
            Math.Max(paper.Margins.Top, area is null ? 0 : Mm(area.OriginHeight)),
            Math.Max(paper.Margins.Right, area is null ? 0 : Mm(width - area.OriginWidth - area.ExtentWidth)),
            Math.Max(paper.Margins.Bottom, area is null ? 0 : Mm(height - area.OriginHeight - area.ExtentHeight)),
            Math.Max(paper.Margins.Left, area is null ? 0 : Mm(area.OriginWidth)));
        System.Windows.Documents.FixedDocument Render(PrintBatch source) =>
            renderer.Document(source, width * 25.4 / 96, height * 25.4 / 96, margins, paper.Gap, CutMarks.IsChecked == true);
        batch = batch with { CreatedAt = DateTimeOffset.Now };
        var document = Render(batch);
        DocumentPreview.Document = null;
        currentBatch = batch;
        if (!ReviewPrint(document, $"{dialog.PrintQueue.Name} • {document.Pages.Count} páginas • margens sup/dir/inf/esq {margins.Top:0.#}/{margins.Right:0.#}/{margins.Bottom:0.#}/{margins.Left:0.#} mm"))
        {
            DocumentPreview.Document = document;
            return;
        }
        var previewTime = batch.CreatedAt;
        batch = batch.ForSubmission(DateTimeOffset.Now);
        // A conferência pode atravessar um minuto ou a meia-noite.
        if (previewTime.Date != batch.CreatedAt.Date || previewTime.Hour != batch.CreatedAt.Hour
            || previewTime.Minute != batch.CreatedAt.Minute)
        {
            ValidatePlateText(batch);
            document = Render(batch);
        }
        currentBatch = batch;
        store.SaveHistory(batch, "Envio iniciado", dialog.PrintQueue.Name);
        try
        {
            dialog.PrintDocument(document.DocumentPaginator, $"Placas {batch.Id[..8]}");
            store.SaveHistory(batch, "Enviado à fila", dialog.PrintQueue.Name);
            Status.Text = "Lote enviado à fila. Confira a saída física na impressora.";
        }
        catch (Exception ex) { store.SaveHistory(batch, "Envio não confirmado", ex.Message); throw; }
        finally { DocumentPreview.Document = document; RefreshHistory(); }
    });
    private bool ReviewPrint(System.Windows.Documents.FixedDocument document, string title)
    {
        var area = SystemParameters.WorkArea;
        var window = new Window
        {
            Owner = this, Title = "Conferir impressão — " + title,
            Width = Math.Min(980, area.Width), Height = Math.Min(720, area.Height),
            MaxWidth = area.Width, MaxHeight = area.Height,
            MinWidth = Math.Min(440, area.Width), MinHeight = Math.Min(320, area.Height),
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var panel = new DockPanel(); var button = new Button { Content = "Confirmar envio à impressora", Margin = new Thickness(12) };
        IconButton.SetIconByKey(button, "Printer");
        button.Click += (_, _) => window.DialogResult = true;
        DockPanel.SetDock(button, Dock.Bottom); panel.Children.Add(button);
        var viewer = new DocumentViewer { Document = document };
        viewer.CommandBindings.Add(new CommandBinding(ApplicationCommands.Print, (_, args) => args.Handled = true, (_, args) => { args.CanExecute = false; args.Handled = true; }));
        panel.Children.Add(viewer); window.Content = panel;
        var confirmed = window.ShowDialog() == true;
        viewer.Document = null;
        return confirmed;
    }
    private void RemoveBatchItemClick(object sender, RoutedEventArgs e)
    {
        if (spreadsheetBatch?.ResolvedItems is { } resolved)
        {
            var spreadsheetIdentities = BatchGrid.SelectedItems.OfType<BatchDisplayRow>().Select(x => x.Identity).ToHashSet();
            if (spreadsheetIdentities.Count == 0) { Status.Text = "Destaque as placas da planilha que deseja remover (Ctrl/Shift+clique para várias)."; return; }
            var remaining = resolved.Where((item, index) =>
                !spreadsheetIdentities.Contains(item.Key ?? $"index:{index}")).ToList();
            spreadsheetBatch = spreadsheetBatch with { ResolvedItems = remaining };
            RefreshBatchGrid();
            InvalidatePreview();
            Status.Text = $"{spreadsheetIdentities.Count} placa(s) removida(s) da planilha; restam {remaining.Sum(x => x.Copies)}.";
            return;
        }
        var rows = BatchGrid.SelectedItems.OfType<BatchDisplayRow>().ToList();
        if (rows.Count == 0) { Status.Text = "Destaque os itens do lote que deseja remover (Ctrl/Shift+clique para vários)."; return; }
        var manualIdentities = rows.Select(x => x.Identity).ToHashSet();
        foreach (var row in basket.Where(x => manualIdentities.Contains(x.Item.Id)).ToList()) basket.Remove(row);
        InvalidatePreview();
        Status.Text = $"{rows.Count} item(ns) removido(s) do lote; restam {basket.Count}.";
    }
    private void EditBatchDescriptionClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (spreadsheetBatch is not null)
            throw new InvalidOperationException("As descrições das placas da planilha vêm das próprias células da planilha.");
        var rows = BatchGrid.SelectedItems.OfType<BatchDisplayRow>().Where(x => x.Item is not null).ToList();
        if (rows.Count != 1)
            throw new InvalidOperationException("Selecione somente um item do lote para editar a descrição.");

        var row = rows[0];
        var original = row.Item!;
        var window = new Window
        {
            Owner = this, Title = "Editar descrições",
            Width = 480, Height = 470, MinWidth = 420, MinHeight = 300,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = "Descrição do produto / placa", Margin = new Thickness(0, 5, 0, 2) });
        var productDescription = new TextBox { Text = original.Description };
        panel.Children.Add(productDescription);
        panel.Children.Add(new TextBlock { Text = "Subdescrição (opcional)", Margin = new Thickness(0, 10, 0, 2) });
        var subDescription = new TextBox { Text = original.SubDescription ?? "" };
        panel.Children.Add(subDescription);
        panel.Children.Add(new TextBlock { Text = "Descrição da família", Margin = new Thickness(0, 10, 0, 2) });
        var familyDescription = new TextBox
        {
            Text = original.FamilyDescription ?? "",
            IsEnabled = !string.IsNullOrWhiteSpace(original.Family),
            ToolTip = string.IsNullOrWhiteSpace(original.Family) ? "Este item não pertence a uma família cadastrada." : null
        };
        panel.Children.Add(familyDescription);
        panel.Children.Add(new TextBlock { Text = "Descrição do grupo", Margin = new Thickness(0, 10, 0, 2) });
        var groupDescription = new TextBox
        {
            Text = original.GroupDescription ?? "",
            IsEnabled = original.Source == SourceKind.Promotion && !string.IsNullOrWhiteSpace(original.GroupCode),
            ToolTip = string.IsNullOrWhiteSpace(original.GroupCode) ? "Este item não pertence a um grupo de promoção." : null
        };
        panel.Children.Add(groupDescription);
        panel.Children.Add(new TextBlock
        {
            Text = (BatchService.IsAggregatePlate(original)
                ? "A subdescrição vale somente para esta placa no lote. "
                : "A descrição e a subdescrição do produto são salvas no cadastro. ")
                + "As descrições da família e do grupo são compartilhadas com os itens correspondentes.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 10),
            Foreground = (Brush)System.Windows.Application.Current.Resources["TextSecondaryBrush"]
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "Salvar" };
        var cancel = new Button { Content = "Cancelar", Margin = new Thickness(6, 0, 0, 0) };
        IconButton.SetIconByKey(save, "Save"); IconButton.SetIconByKey(cancel, "X");
        cancel.Click += (_, _) => window.DialogResult = false;
        save.Click += (_, _) => Run(() =>
        {
            var revised = BatchService.EditDescriptions(store, basket.Select(entry => entry.Item), original,
                productDescription.Text, subDescription.Text, familyDescription.Text, groupDescription.Text);
            for (var index = 0; index < basket.Count; index++)
                basket[index].Item = revised[index];

            RefreshBatchGrid();
            InvalidatePreview();
            RefreshProducts();
            Status.Text = "Descrições atualizadas no lote e no cadastro, quando aplicável.";
            window.DialogResult = true;
        });
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        window.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        window.ShowDialog();
    });
    private void ClearBatchClick(object sender, RoutedEventArgs e)
    {
        if (basket.Count > 1 && MessageBox.Show(this, $"Remover todos os {basket.Count} itens do lote?", "Limpar lote",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        basket.Clear();
        spreadsheetBatch = null;
        unmarkedPlates.Clear();
        OfferTitleBox.Clear();
        preserveBatchOrder = false;
        RefreshBatchGrid();
        InvalidatePreview();
    }
    private void BatchGridKeyDown(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox || e.Key != Key.Delete) return;
        RemoveBatchItemClick(sender, e); e.Handled = true;
    }
    private void BatchGridMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Cliques rápidos na caixa de marcação não devem abrir o editor de descrição.
        if (BatchGrid.CurrentCell.Column == BatchGrid.Columns[0]) return;
        if (e.OriginalSource is not DependencyObject source
            || ItemsControl.ContainerFromElement(BatchGrid, source) is not DataGridRow rowContainer
            || BatchGrid.ItemContainerGenerator.ItemFromContainer(rowContainer) is not BatchDisplayRow row)
            return;

        BatchGrid.SelectedItems.Clear();
        BatchGrid.SelectedItem = row;
        EditBatchDescriptionClick(sender, e);
        e.Handled = true;
    }
    private void RefreshHistory() => HistoryGrid.ItemsSource = store.History();
    private void RefreshHistoryClick(object sender, RoutedEventArgs e) => Run(RefreshHistory);
    private void LoadHistoryClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        if (HistoryGrid.SelectedItem is not HistoryEntry history) return;
        if (basket.Count > 0 && MessageBox.Show(this, "Substituir os itens do lote atual?", "Carregar histórico", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        basket.Clear();
        spreadsheetBatch = null;
        unmarkedPlates.Clear();
        preserveBatchOrder = true;
        if (history.Batch.BatchType == "spreadsheet")
        {
            if (history.Batch.ResolvedItems is null)
                throw new InvalidOperationException("Esta entrada antiga de planilha não possui placas resolvidas.");
            spreadsheetBatch = history.Batch;
        }
        else
        {
            foreach (var item in history.Batch.Items) basket.Add(new(item.Product, item.Copies));
        }
        RefreshBatchGrid();
        var snapshot = JsonSerializer.Deserialize<PlateTemplate>(JsonSerializer.Serialize(history.Batch.Template))!;
        snapshot.Id = Guid.NewGuid().ToString("N"); snapshot.Name += " (histórico)";
        SelectBatchSnapshot(snapshot);
        OfferTitleBox.Text = history.Batch.OfferTitle ?? "";
        SaleDate.SelectedDate = DateTime.Today; InvalidatePreview(); Tabs.SelectedIndex = 2;
    });
    private void BackupClick(object sender, RoutedEventArgs e) => Run(() =>
    {
        var dialog = new SaveFileDialog { Filter = "Backup SQLite|*.db", FileName = $"placas-backup-{DateTime.Now:yyyyMMdd}.db" };
        if (dialog.ShowDialog(this) == true) { store.Backup(dialog.FileName); Status.Text = "Backup concluído."; }
    });
    private void OpenDataClick(object sender, RoutedEventArgs e) => Run(() => Process.Start(new ProcessStartInfo(App.DataDirectory) { UseShellExecute = true }));
}
