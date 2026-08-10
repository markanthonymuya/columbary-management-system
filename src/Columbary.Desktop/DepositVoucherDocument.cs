using System.Windows;using System.Windows.Controls;using System.Windows.Documents;using System.Windows.Media;using Columbary.Application;
namespace Columbary.Desktop;
internal static class DepositVoucherDocument
{
 public static FlowDocument Create(DepositEntry x,OrganizationProfile org)
 {
  var d=new FlowDocument{FontFamily=new FontFamily("Segoe UI"),FontSize=11};
  d.Blocks.Add(new Paragraph(new Run(org.Name)){FontSize=18,FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,0,0,3)});
  d.Blocks.Add(new Paragraph(new Run($"{org.Address??""}{(!string.IsNullOrWhiteSpace(org.Address)&&!string.IsNullOrWhiteSpace(org.PhoneNumber)?"  |  ":"")}{org.PhoneNumber??""}")){FontSize=9,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,0,0,14)});
  d.Blocks.Add(new Paragraph(new Run("DEPOSIT VOUCHER")){FontSize=16,FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center});
  var numberLine=new Paragraph{Margin=new Thickness(0,12,0,14)};numberLine.Inlines.Add(new Run("Voucher No.: "));numberLine.Inlines.Add(new Run(x.DocumentNumber){FontSize=15,FontWeight=FontWeights.Bold});numberLine.Inlines.Add(new Run("                                      Date: "));numberLine.Inlines.Add(new Run($"{x.Date:MMMM d, yyyy}"){FontWeight=FontWeights.Bold});d.Blocks.Add(numberLine);
  Add(d,"Deposit Type",x.DepositType);Add(d,"Destination / Bank",x.Destination);Add(d,"Proof Reference",x.ProofReference??"-");Add(d,"Double Entry — Debit",x.DebitAccount);Add(d,"Double Entry — Credit",x.CreditAccount);Add(d,"Amount",x.AmountDisplay);Add(d,"Amount in Words",MoneyInWords.PhilippinePeso(x.Amount));Add(d,"Remarks",x.Remarks??"-");
  var signatures=new Table{CellSpacing=16,Margin=new Thickness(0,48,0,0)};for(var i=0;i<2;i++)signatures.Columns.Add(new TableColumn());var group=new TableRowGroup();signatures.RowGroups.Add(group);var row=new TableRow();foreach(var signature in new[]{(org.PreparedBy,"Prepared by"),(org.CheckedBy,"Checked by")})row.Cells.Add(new TableCell(new Paragraph(new Run($"{signature.Item1?.ToUpperInvariant()??""}\n______________________\n{signature.Item2}")){TextAlignment=TextAlignment.Center}));group.Rows.Add(row);d.Blocks.Add(signatures);return d;
 }
 private static void Add(FlowDocument d,string label,string value){var p=new Paragraph{BorderBrush=Brushes.LightGray,BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,5,0,6),Margin=new Thickness(0)};p.Inlines.Add(new Run(label+":  "));p.Inlines.Add(new Run(value){FontWeight=FontWeights.Bold});d.Blocks.Add(p);}
}
