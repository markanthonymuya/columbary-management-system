using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Columbary.Application;
using Columbary.Domain;

namespace Columbary.Desktop;

internal static class StatementOfAccountDocument
{
    public static FlowDocument Create(AccountSnapshot account, OrganizationProfile organization, string preparedBy)
    {
        var document = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), FontSize = 9.5, PagePadding = new Thickness(42), ColumnWidth = double.PositiveInfinity };
        document.Blocks.Add(new Paragraph(new Run(organization.Name)) { FontSize = 18, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 3) });
        var contact = string.Join("  |  ", new[] { organization.Address, organization.PhoneNumber }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (contact.Length > 0) document.Blocks.Add(new Paragraph(new Run(contact)) { FontSize = 9, Foreground = Brushes.DimGray, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 12) });
        document.Blocks.Add(new Paragraph(new Run("STATEMENT OF ACCOUNT")) { FontSize = 16, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 14) });
        document.Blocks.Add(new Paragraph(new Run($"Donor: {account.CustomerName ?? "—"}\nNiche / Location: {NicheCode.DescribeLocation(account.NicheCode, true)}\nStatement date: {DateTime.Today:MMMM d, yyyy}")) { Margin = new Thickness(0, 0, 0, 14) });

        var table = new Table { CellSpacing = 0, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
        foreach (var width in new[] { 68d, 62d, 78d, 220d, 72d, 72d, 83d }) table.Columns.Add(new TableColumn { Width = new GridLength(width) });
        var group = new TableRowGroup(); table.RowGroups.Add(group);
        Row(group, true, "Date", "Type", "Reference", "Description", "Charge", "Payment", "Balance");
        decimal balance = 0;
        foreach (var item in account.Transactions.Where(x => x.Kind != TransactionKind.Reversal && !x.IsReversed).OrderBy(x => x.Date).ThenBy(x => x.RecordedAt))
        {
            var charge = item.Kind == TransactionKind.Charge ? item.Amount : 0;
            var payment = item.Kind is TransactionKind.Payment or TransactionKind.Credit ? item.Amount : 0;
            balance += charge - payment;
            Row(group, false, item.Date.ToString("yyyy-MM-dd"), item.KindLabel, item.ReceiptNumber ?? "—", item.Description ?? item.AccountName,
                charge == 0 ? "—" : Money(charge), payment == 0 ? "—" : Money(payment), Money(Math.Max(0, balance)));
        }
        document.Blocks.Add(table);
        document.Blocks.Add(new Paragraph(new Run($"CURRENT OUTSTANDING BALANCE: {Money(account.Balance)}")) { FontSize = 14, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 14, 0, 0) });
        document.Blocks.Add(new Paragraph(new Run($"{preparedBy.ToUpperInvariant()}\n____________________________\nPrepared by\n\nPrinted: {DateTime.Now:MMMM d, yyyy h:mm:ss tt}")) { FontSize = 9, Margin = new Thickness(0, 40, 0, 0) });
        return document;
    }

    private static string Money(decimal value) => value.ToString("₱#,##0.00");
    private static void Row(TableRowGroup group, bool header, params string[] values)
    {
        var row = new TableRow { Background = header ? new SolidColorBrush(Color.FromRgb(225, 233, 241)) : Brushes.White };
        foreach (var value in values) row.Cells.Add(new TableCell(new Paragraph(new Run(value)) { Margin = new Thickness(3,2,3,2), LineHeight=14, FontWeight = header ? FontWeights.Bold : FontWeights.Normal }) { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(.5) });
        group.Rows.Add(row);
    }
}
