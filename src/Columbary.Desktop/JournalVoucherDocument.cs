using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class JournalVoucherDocument
{
 public static FlowDocument Create(JournalEntryDetail x,OrganizationProfile org)
 {
  var d=new FlowDocument{FontFamily=new FontFamily("Segoe UI"),FontSize=11,PagePadding=new Thickness(45),ColumnWidth=double.PositiveInfinity};
  d.Blocks.Add(new Paragraph(new Run(org.Name)){TextAlignment=TextAlignment.Center,FontSize=18,FontWeight=FontWeights.Bold,Margin=new Thickness(0)});if(!string.IsNullOrWhiteSpace(org.Address))d.Blocks.Add(new Paragraph(new Run(org.Address)){TextAlignment=TextAlignment.Center,Margin=new Thickness(0)});if(!string.IsNullOrWhiteSpace(org.PhoneNumber))d.Blocks.Add(new Paragraph(new Run(org.PhoneNumber)){TextAlignment=TextAlignment.Center,Margin=new Thickness(0)});
  d.Blocks.Add(new Paragraph(new Run("JOURNAL VOUCHER")){TextAlignment=TextAlignment.Center,FontSize=16,FontWeight=FontWeights.Bold,Margin=new Thickness(0,14,0,8)});
  var h=new Paragraph{Margin=new Thickness(0,4,0,10)};h.Inlines.Add(new Run("Voucher No.: "));h.Inlines.Add(new Run(x.Header.DocumentNumber){FontSize=15,FontWeight=FontWeights.Bold});h.Inlines.Add(new Run($"                         Date: {x.Header.Date:MMMM d, yyyy}"));d.Blocks.Add(h);d.Blocks.Add(new Paragraph(new Run($"Reference: {x.Header.Reference??"-"}\nExplanation: {x.Header.Explanation}")));
  var table=new Table{CellSpacing=0};foreach(var w in new[]{65d,250d,100d,100d})table.Columns.Add(new TableColumn{Width=new GridLength(w)});var group=new TableRowGroup();table.RowGroups.Add(group);var header=new TableRow();foreach(var text in new[]{"Code","Account","Debit","Credit"})header.Cells.Add(Cell(text,true));group.Rows.Add(header);foreach(var l in x.Lines){var row=new TableRow();row.Cells.Add(Cell(l.AccountCode));row.Cells.Add(Cell(l.AccountName));row.Cells.Add(Cell(l.DebitDisplay));row.Cells.Add(Cell(l.CreditDisplay));group.Rows.Add(row);}var total=new TableRow();total.Cells.Add(Cell(""));total.Cells.Add(Cell("TOTAL",true));total.Cells.Add(Cell($"₱{x.Header.TotalDebit:N2}",true));total.Cells.Add(Cell($"₱{x.Header.TotalCredit:N2}",true));group.Rows.Add(total);d.Blocks.Add(table);
  d.Blocks.Add(new Paragraph(new Run($"In Words: {MoneyInWords.PhilippinePeso(x.Header.TotalDebit)}")){FontWeight=FontWeights.Bold,Margin=new Thickness(0,10,0,0)});
  var prepared=string.IsNullOrWhiteSpace(org.PreparedBy)?x.Header.PreparedBy:org.PreparedBy;var sig=new Table{Margin=new Thickness(0,48,0,0)};for(var i=0;i<3;i++)sig.Columns.Add(new TableColumn{Width=new GridLength(170)});var sg=new TableRowGroup();sig.RowGroups.Add(sg);var sr=new TableRow();foreach(var signature in new[]{(prepared,"Prepared by"),(org.CheckedBy,"Checked by"),(org.ApprovedBy,"Approved by")})sr.Cells.Add(new TableCell(new Paragraph(new Run($"{signature.Item1?.ToUpperInvariant()??""}\n________________________\n{signature.Item2}")){TextAlignment=TextAlignment.Center}));sg.Rows.Add(sr);d.Blocks.Add(sig);d.Blocks.Add(new Paragraph(new Run($"Printed: {DateTime.Now:MMMM d, yyyy h:mm:ss tt}")){TextAlignment=TextAlignment.Right,FontSize=8,Margin=new Thickness(0,25,0,0)});return d;
 }
 private static TableCell Cell(string text,bool bold=false)=>new(new Paragraph(new Run(text){FontWeight=bold?FontWeights.Bold:FontWeights.Normal}){Margin=new Thickness(4)}){BorderBrush=Brushes.Gray,BorderThickness=new Thickness(.5),Padding=new Thickness(3)};
}
