using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Columbary.Desktop;

public partial class PrintPreviewWindow : Window
{
    private readonly FlowDocument _document;
    private readonly string _jobTitle;
    private readonly bool _landscape;
    private readonly bool _isRegister;
    private readonly bool _isFormalFinancialReport;
    private readonly bool _hasNoTopMargin;
    private string _headerOrganization="";
    private string _headerAddress="";
    private string _headerTitle="";

    public PrintPreviewWindow(FlowDocument document, string title, bool landscape = false)
    {
        _document = document;
        _jobTitle = title;
        _landscape = landscape;
        _isRegister=title.Contains("Register",StringComparison.OrdinalIgnoreCase);
        _isFormalFinancialReport=title.StartsWith("Statement of Assets",StringComparison.OrdinalIgnoreCase)||title.StartsWith("Statement of Receipts",StringComparison.OrdinalIgnoreCase)||title.StartsWith("Cash Position",StringComparison.OrdinalIgnoreCase)||title.StartsWith("Trial Balance",StringComparison.OrdinalIgnoreCase);
        _hasNoTopMargin=title.StartsWith("Petty Cash Voucher",StringComparison.OrdinalIgnoreCase);
        InitializeComponent();
        PreviewTitleText.Text = title;
        if(_isRegister)
        {
            PreviewViewer.Background=Brushes.White;
            _document.Background=Brushes.White;
            ExtractRegisterHeader();
            PreviewHeaderText.Text=$"{_headerOrganization}\n{_headerAddress}\n{_headerTitle}";
        }
        if(_isFormalFinancialReport){PreviewStampText.HorizontalAlignment=HorizontalAlignment.Right;PreviewStampText.TextAlignment=TextAlignment.Right;PreviewStampText.Margin=new Thickness(0,48,18,0);}
        ConfigurePage(
            landscape ? LetterPrintSettings.PortraitHeight : LetterPrintSettings.PortraitWidth,
            landscape ? LetterPrintSettings.PortraitWidth : LetterPrintSettings.PortraitHeight);
        PreviewViewer.Document = _document;
        var paginator=((IDocumentPaginatorSource)_document).DocumentPaginator;
        paginator.ComputePageCount();
        PreviewStampText.Text=$"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}\nPage 1 of {paginator.PageCount}";
    }

    private void ExtractRegisterHeader()
    {
        var paragraphs=_document.Blocks.OfType<Paragraph>().Take(4).ToList();
        if(paragraphs.Count<3)return;
        _headerOrganization=PlainText(paragraphs[0]);
        var titleIndex=paragraphs.FindIndex(1,x=>PlainText(x).Contains("REGISTER",StringComparison.OrdinalIgnoreCase));
        if(titleIndex<1)return;
        _headerTitle=PlainText(paragraphs[titleIndex]);
        _headerAddress=string.Join(" ",paragraphs.Skip(1).Take(titleIndex-1).Select(PlainText).Where(x=>!string.IsNullOrWhiteSpace(x)));
        for(var index=titleIndex;index>=0;index--)_document.Blocks.Remove(paragraphs[index]);
    }

    private void ConfigurePage(double width, double height)
    {
        _document.PageWidth = width;
        _document.PageHeight = height;
        _document.PagePadding = _hasNoTopMargin
            ? new Thickness(36,0,36,42)
            : _isFormalFinancialReport?new Thickness(36,96,36,42):new Thickness(72,174,36,42);
        _document.ColumnWidth = double.PositiveInfinity;
        KeepTableRowsTogether();
    }

    private void KeepTableRowsTogether()
    {
        foreach (var table in _document.Blocks.OfType<Table>())
        foreach (var cell in table.RowGroups.SelectMany(x => x.Rows).SelectMany(x => x.Cells))
        foreach (var paragraph in cell.Blocks.OfType<Paragraph>())
            paragraph.KeepTogether = true;
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new PrintDialog();
            LetterPrintSettings.Apply(dialog, _landscape);
            if (dialog.ShowDialog() != true) return;
            ConfigurePage(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
            var headings = _document.Blocks.OfType<Paragraph>().Take(4).Select(PlainText).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            var organization = _isRegister?_headerOrganization:headings.FirstOrDefault() ?? "";
            var address = _isRegister?_headerAddress:headings.Skip(1).FirstOrDefault(x => !LooksLikeDocumentTitle(x)) ?? "";
            var printTitle=_isRegister?_headerTitle:_jobTitle;
            var paginator = new FilingDocumentPaginator(
                ((IDocumentPaginatorSource)_document).DocumentPaginator,
                DateTime.Now, organization, address, printTitle,_isRegister,_isFormalFinancialReport);
            dialog.PrintDocument(paginator, _jobTitle);
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Unable to print document", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string PlainText(Paragraph paragraph) =>
        new TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text.Trim();

    private static bool LooksLikeDocumentTitle(string value) =>
        value.StartsWith("Period:", StringComparison.OrdinalIgnoreCase) ||
        value.Length < 80 && value.Any(char.IsLetter) && value == value.ToUpperInvariant();

    private void ZoomOut_Click(object sender, RoutedEventArgs e) =>
        PreviewViewer.Zoom = Math.Max(PreviewViewer.MinZoom, PreviewViewer.Zoom - 15);
    private void ActualSize_Click(object sender, RoutedEventArgs e) => PreviewViewer.Zoom = 100;
    private void ZoomIn_Click(object sender, RoutedEventArgs e) =>
        PreviewViewer.Zoom = Math.Min(PreviewViewer.MaxZoom, PreviewViewer.Zoom + 15);
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

internal sealed class FilingDocumentPaginator : DocumentPaginator
{
    private readonly DocumentPaginator _inner;
    private readonly DateTime _printedAt;
    private readonly string _organization;
    private readonly string _address;
    private readonly string _title;
    private readonly bool _drawHeaderOnFirstPage;
    private readonly bool _metadataRight;

    public FilingDocumentPaginator(DocumentPaginator inner, DateTime printedAt, string organization, string address, string title,bool drawHeaderOnFirstPage=false,bool metadataRight=false)
    {
        _inner = inner;
        _printedAt = printedAt;
        _organization = organization;
        _address = address;
        _title = title;
        _drawHeaderOnFirstPage=drawHeaderOnFirstPage;
        _metadataRight=metadataRight;
        _inner.ComputePageCount();
    }

    public override bool IsPageCountValid => _inner.IsPageCountValid;
    public override int PageCount => _inner.PageCount;
    public override Size PageSize { get => _inner.PageSize; set => _inner.PageSize = value; }
    public override IDocumentPaginatorSource Source => _inner.Source;

    public override DocumentPage GetPage(int pageNumber)
    {
        var page = _inner.GetPage(pageNumber);
        var root = new ContainerVisual();
        root.Children.Add(page.Visual);
        var header = new DrawingVisual();
        using (var dc = header.RenderOpen())
        {
            if (pageNumber > 0||_drawHeaderOnFirstPage)
            {
                DrawLeft(dc, _organization, 82, 13, FontWeights.Bold);
                if (!string.IsNullOrWhiteSpace(_address))
                    DrawLeft(dc, _address, 102, 9.5, FontWeights.Normal);
                DrawLeft(dc, _title, 122, 11, FontWeights.Bold);
            }

            var stamp = $"Printed: {_printedAt:MMM d, yyyy h:mm:ss tt}\nPage {pageNumber + 1} of {PageCount}";
            var formatted = new FormattedText(stamp, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 9.5, Brushes.Black, 1.0) { TextAlignment = _metadataRight?TextAlignment.Right:TextAlignment.Left };
            dc.DrawText(formatted,_metadataRight?new Point(PageSize.Width-18,48):new Point(72,48));
        }
        root.Children.Add(header);
        return new DocumentPage(root, page.Size, page.BleedBox, page.ContentBox);
    }

    private void DrawCentered(DrawingContext dc, string text, double top, double size, FontWeight weight)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            typeface, size, Brushes.Black, 1.0)
        {
            TextAlignment = TextAlignment.Center,
            MaxTextWidth = Math.Max(100, PageSize.Width - 280)
        };
        dc.DrawText(formatted, new Point(PageSize.Width / 2, top));
    }

    private void DrawLeft(DrawingContext dc,string text,double top,double size,FontWeight weight)
    {
        if(string.IsNullOrWhiteSpace(text))return;
        var formatted=new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Courier New"),FontStyles.Normal,weight,FontStretches.Normal),
            size,Brushes.Black,1.0)
        {
            TextAlignment=TextAlignment.Left,
            MaxTextWidth=Math.Max(100,PageSize.Width-72-275),
            MaxLineCount=1,
            Trimming=TextTrimming.CharacterEllipsis
        };
        dc.DrawText(formatted,new Point(72,top));
    }
}
