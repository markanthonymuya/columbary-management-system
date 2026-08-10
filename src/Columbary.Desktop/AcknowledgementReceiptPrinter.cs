using System.IO;using System.Text.Json;using System.Windows;using System.Windows.Controls;using System.Windows.Documents;using System.Windows.Media;using Columbary.Application;using Columbary.Domain;
namespace Columbary.Desktop;
internal static class AcknowledgementReceiptPrinter
{
 public static void Print(AccountTransactionItem item,string nicheCode,string? donor,OrganizationProfile organization)
 {
  if(item.Kind is not (TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance))throw new InvalidOperationException("Select a posted payment, donation, or customer advance to print its acknowledgment receipt.");
  if(ShowDesigned(item.Date,item.ReceiptNumber,item.AccountName,item.Description,item.Amount,item.RecordedBy,nicheCode,donor,organization))return;
  var dialog=new PrintDialog();LetterPrintSettings.Apply(dialog);if(dialog.ShowDialog()!=true)return;var document=Create(item.Date,item.ReceiptNumber,item.AccountName,item.Description,item.Amount,item.RecordedBy,nicheCode,donor,organization);
  document.PageWidth=dialog.PrintableAreaWidth;document.PageHeight=dialog.PrintableAreaHeight;document.PagePadding=new Thickness(48);document.ColumnWidth=double.PositiveInfinity;dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator,$"Acknowledgment Receipt {item.ReceiptNumber}");
 }
 public static void Print(TransactionRegisterItem item,OrganizationProfile organization)
 {
  if(item.Kind is not (TransactionKind.Payment or TransactionKind.Donation or TransactionKind.CustomerAdvance)||item.Status!="Posted")throw new InvalidOperationException("Select a posted payment, donation, or customer advance to print or reprint its acknowledgment receipt.");
  if(ShowDesigned(item.Date,item.ReceiptNumber,item.AccountName,item.Description,item.Amount,item.RecordedBy,item.NicheCode,item.CustomerName,organization))return;
  var dialog=new PrintDialog();LetterPrintSettings.Apply(dialog);if(dialog.ShowDialog()!=true)return;var document=Create(item.Date,item.ReceiptNumber,item.AccountName,item.Description,item.Amount,item.RecordedBy,item.NicheCode,item.CustomerName,organization);
  document.PageWidth=dialog.PrintableAreaWidth;document.PageHeight=dialog.PrintableAreaHeight;document.PagePadding=new Thickness(48);document.ColumnWidth=double.PositiveInfinity;dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator,$"Acknowledgment Receipt {item.ReceiptNumber}");
 }
 private static FlowDocument Create(DateOnly date,string? receipt,string account,string? description,decimal amount,string prepared,string niche,string? donor,OrganizationProfile organization)
 {
  var d=new FlowDocument{FontFamily=new FontFamily("Segoe UI"),FontSize=11,Foreground=Brushes.Black};
  var timestamp=new Paragraph(new Run($"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}")){TextAlignment=TextAlignment.Right,FontSize=8,Margin=new Thickness(0,0,0,2)};d.Blocks.Add(timestamp);
  d.Blocks.Add(new Paragraph(new Run(organization.Name)){TextAlignment=TextAlignment.Center,FontSize=18,FontWeight=FontWeights.Bold,Margin=new Thickness(0)});
  var contact=string.Join(" • ",new[]{organization.Address,organization.PhoneNumber}.Where(x=>!string.IsNullOrWhiteSpace(x)));if(contact.Length>0)d.Blocks.Add(new Paragraph(new Run(contact)){TextAlignment=TextAlignment.Center,FontSize=9,Margin=new Thickness(0,2,0,12)});
  d.Blocks.Add(new Paragraph(new Run("ACKNOWLEDGMENT RECEIPT")){TextAlignment=TextAlignment.Center,FontSize=15,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,16)});
  var receiptLine=new Paragraph{Margin=new Thickness(0,0,0,14)};receiptLine.Inlines.Add(new Run("Receipt No.: "));receiptLine.Inlines.Add(new Run(receipt??"—"){FontWeight=FontWeights.Bold,FontSize=14});receiptLine.Inlines.Add(new Run($"                                      Date: {date:MMMM d, yyyy}"));d.Blocks.Add(receiptLine);
  Add(d,"Received from / Donor",donor??"—");Add(d,"Block / Location",NicheCode.DescribeLocation(niche,true));Add(d,"Account",account);Add(d,"Amount",amount.ToString("₱#,##0.00"));Add(d,"Amount in words",MoneyInWords.PhilippinePeso(amount));Add(d,"Description",description??"Receipt transaction");
  d.Blocks.Add(new Paragraph(new Run($"{prepared.ToUpperInvariant()}\n____________________________\nPrepared by")){TextAlignment=TextAlignment.Left,Margin=new Thickness(0,38,0,0)});return d;
 }
 private static void Add(FlowDocument d,string label,string value){var p=new Paragraph{Margin=new Thickness(0,5,0,5)};p.Inlines.Add(new Run(label+": "));p.Inlines.Add(new Run(value){FontWeight=FontWeights.Bold});d.Blocks.Add(p);}
 private static bool ShowDesigned(DateOnly date,string? receipt,string account,string? description,decimal amount,string prepared,string niche,string? donor,OrganizationProfile organization)
 {
  try
  {
   var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ColumbaryManagementSystem","print-templates.json");if(!File.Exists(path))return false;
   var templates=JsonSerializer.Deserialize<List<PrintTemplateProfile>>(File.ReadAllText(path))??[];var source=templates.Where(x=>x.Published&&x.DocumentType=="Acknowledgement Receipt").OrderByDescending(x=>x.ModifiedAt).FirstOrDefault();if(source is null)return false;
   var elements=source.Elements?.Select(x=>x with{}).ToList()??[];var words=MoneyInWords.PhilippinePeso(amount);var location=NicheCode.DescribeLocation(niche,true);var hasWords=elements.Any(x=>x.Key=="AmountInWordsValue");var hasLocation=elements.Any(x=>x.Key=="BlockLocationValue");Set(elements,"CurrentUserValue",prepared.ToUpperInvariant());Set(elements,"Organization",organization.Name);Set(elements,"Address",organization.Address??"");Set(elements,"Phone",organization.PhoneNumber??"");Set(elements,"PrintTimestamp",$"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}");Set(elements,"Title","ACKNOWLEDGMENT RECEIPT");Set(elements,"DocumentNumberValue",receipt??"—");Set(elements,"DateValue",date.ToString("MMMM d, yyyy"));Set(elements,"PartyValue",donor??"—");Set(elements,"BlockLocationValue",location);Set(elements,"AmountValue",hasWords?amount.ToString("₱#,##0.00"):$"{amount:₱#,##0.00}\nIn Words: {words}");Set(elements,"AmountInWordsValue",words);Set(elements,"DescriptionValue",$"{(hasLocation?"":$"Block / Location: {location}\n")}Account: {account}\n{description??"Donation"}");Set(elements,"Prepared",$"{prepared.ToUpperInvariant()}\n________________\nPrepared by");
   var profile=source with{Elements=elements};var preview=new DesignerPrintPreviewWindow(profile,$"Acknowledgment Receipt {receipt}");if(System.Windows.Application.Current?.Windows.OfType<Window>().FirstOrDefault(x=>x.IsActive) is {} owner)preview.Owner=owner;preview.ShowDialog();return true;
  }catch{return false;}
 }
 private static void Set(List<DesignerElementProfile> elements,string key,string value){if(elements.FirstOrDefault(x=>x.Key==key) is {} item)item.Text=value;}
}
