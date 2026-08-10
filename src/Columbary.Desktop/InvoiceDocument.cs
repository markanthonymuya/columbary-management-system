using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

internal static class InvoiceDocument
{
    public static void ShowPreview(DonorInvoice invoice, OrganizationProfile organization, Window owner)
    {
        if (LoadDesigned(invoice, organization) is { } profile)
            new DesignerPrintPreviewWindow(profile, $"Invoice {invoice.InvoiceNumber}") { Owner = owner }.ShowDialog();
        else
            new PrintPreviewWindow(Create(invoice, organization), $"Invoice {invoice.InvoiceNumber}") { Owner = owner }.ShowDialog();
    }

    private static PrintTemplateProfile? LoadDesigned(DonorInvoice invoice, OrganizationProfile organization)
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ColumbaryManagementSystem", "print-templates.json");
            if (!File.Exists(path)) return null;
            var source = (JsonSerializer.Deserialize<List<PrintTemplateProfile>>(File.ReadAllText(path)) ?? [])
                .Where(x => x.Published && x.DocumentType == "Invoice").OrderByDescending(x => x.ModifiedAt).FirstOrDefault();
            if (source is null) return null;
            var elements = source.Elements?.Select(x => x with { }).ToList() ?? [];
            Set(elements, "Organization", organization.Name);
            Set(elements, "CurrentUserValue", invoice.PreparedBy.ToUpperInvariant());
            Set(elements, "Address", organization.Address ?? "");
            Set(elements, "Phone", organization.PhoneNumber ?? "");
            Set(elements, "PrintTimestamp", $"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}");
            Set(elements, "Title", "INVOICE");
            Set(elements, "DocumentNumberValue", invoice.InvoiceNumber);
            Set(elements, "DateValue", invoice.InvoiceDate.ToString("MMMM d, yyyy"));
            Set(elements, "PartyValue", invoice.DonorName ?? "—");
            Set(elements, "DueDateValue", invoice.DueDate.ToString("MMMM d, yyyy"));
            Set(elements, "BlockLocationValue", NicheCode.DescribeLocation(invoice.NicheCode, true));
            Set(elements, "StatusValue", "PAYMENT DUE");
            var lines = new StringBuilder();
            foreach (var line in invoice.Lines)
                lines.AppendLine($"{line.AccountCode,-9}{line.Description,-67}{line.AmountDisplay,14}");
            Set(elements, "LineItemsValue", lines.ToString().TrimEnd());
            Set(elements, "AmountValue", invoice.TotalDisplay);
            Set(elements, "PaymentInstructionValue", $"Please pay on or before {invoice.DueDate:MMMM d, yyyy}. Kindly use {invoice.InvoiceNumber} as the payment reference.");
            Set(elements, "Prepared", $"{PreparedName(organization,invoice.PreparedBy)}\n________________\nPrepared by");
            Set(elements, "Checked", $"{organization.CheckedBy?.ToUpperInvariant()??""}\n________________\nChecked by");
            Set(elements, "Approved", $"{organization.ApprovedBy?.ToUpperInvariant()??""}\n________________\nApproved by");
            return source with { Elements = elements };
        }
        catch { return null; }
    }

    private static void Set(List<DesignerElementProfile> elements, string key, string value)
    {
        if (elements.FirstOrDefault(x => x.Key == key) is { } item) item.Text = value;
    }

    public static FlowDocument Create(DonorInvoice invoice, OrganizationProfile organization)
    {
        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"), FontSize = 11,
            PagePadding = new Thickness(48), ColumnWidth = double.PositiveInfinity
        };

        document.Blocks.Add(new Paragraph(new Run(organization.Name))
        { FontSize = 19, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 3) });
        var contact = string.Join("  |  ", new[] { organization.Address, organization.PhoneNumber }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (contact.Length > 0) document.Blocks.Add(new Paragraph(new Run(contact))
        { FontSize = 9.5, TextAlignment = TextAlignment.Center, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 15) });
        document.Blocks.Add(new Paragraph(new Run("INVOICE"))
        { FontSize = 18, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 18) });

        var details = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 18) };
        details.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        details.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var detailRows = new TableRowGroup(); details.RowGroups.Add(detailRows);
        DetailRow(detailRows, "Invoice Number", invoice.InvoiceNumber, "Invoice Date", invoice.InvoiceDate.ToString("MMMM d, yyyy"));
        DetailRow(detailRows, "Donor", invoice.DonorName ?? "—", "Due Date", invoice.DueDate.ToString("MMMM d, yyyy"));
        DetailRow(detailRows, "Niche / Location", NicheCode.DescribeLocation(invoice.NicheCode, true), "Status", "PAYMENT DUE");
        document.Blocks.Add(details);

        var items = new Table { CellSpacing = 0, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
        items.Columns.Add(new TableColumn { Width = new GridLength(75) });
        items.Columns.Add(new TableColumn { Width = new GridLength(430) });
        items.Columns.Add(new TableColumn { Width = new GridLength(120) });
        var rows = new TableRowGroup(); items.RowGroups.Add(rows);
        ItemRow(rows, true, "CODE", "DESCRIPTION OF UNPAID CHARGE", "AMOUNT");
        foreach (var line in invoice.Lines) ItemRow(rows, false, line.AccountCode, line.Description, line.AmountDisplay);
        document.Blocks.Add(items);

        document.Blocks.Add(new Paragraph(new Run($"TOTAL AMOUNT DUE   {invoice.TotalDisplay}"))
        { FontSize = 15, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 16, 0, 5) });
        document.Blocks.Add(new Paragraph(new Run($"Please pay on or before {invoice.DueDate:MMMM d, yyyy}. Kindly use {invoice.InvoiceNumber} as the payment reference."))
        { FontSize = 10.5, Padding = new Thickness(10), Background = new SolidColorBrush(Color.FromRgb(241, 246, 250)), Margin = new Thickness(0, 10, 0, 0) });
        document.Blocks.Add(new Paragraph(new Run($"{PreparedName(organization,invoice.PreparedBy)}\n____________________________\nPrepared by"))
        { Margin = new Thickness(0, 48, 0, 0) });
        document.Blocks.Add(new Paragraph(new Run($"Printed: {DateTime.Now:MMMM d, yyyy h:mm:ss tt}"))
        { FontSize = 8, Foreground = Brushes.DimGray, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 20, 0, 0) });
        return document;
    }
    private static string PreparedName(OrganizationProfile organization,string fallback)
        =>(string.IsNullOrWhiteSpace(organization.PreparedBy)?fallback:organization.PreparedBy).ToUpperInvariant();

    private static void DetailRow(TableRowGroup group, string leftLabel, string leftValue, string rightLabel, string rightValue)
    {
        var row = new TableRow();
        row.Cells.Add(DetailCell(leftLabel, leftValue)); row.Cells.Add(DetailCell(rightLabel, rightValue)); group.Rows.Add(row);
    }

    private static TableCell DetailCell(string label, string value)
    {
        var paragraph = new Paragraph { Margin = new Thickness(8, 5, 14, 5) };
        paragraph.Inlines.Add(new Run(label + ": ") { Foreground = Brushes.DimGray });
        paragraph.Inlines.Add(new Run(value) { FontWeight = FontWeights.Bold });
        return new TableCell(paragraph) { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, .5) };
    }

    private static void ItemRow(TableRowGroup group, bool header, string code, string description, string amount)
    {
        var row = new TableRow { Background = header ? new SolidColorBrush(Color.FromRgb(225, 233, 241)) : Brushes.White };
        var values = new[] { code, description, amount };
        for (var i = 0; i < values.Length; i++) row.Cells.Add(new TableCell(new Paragraph(new Run(values[i]))
        { Margin = new Thickness(5, 3, 5, 3), FontWeight = header ? FontWeights.Bold : FontWeights.Normal, TextAlignment = i == 2 ? TextAlignment.Right : TextAlignment.Left, LineHeight = 15 })
        { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(.5) });
        group.Rows.Add(row);
    }
}
