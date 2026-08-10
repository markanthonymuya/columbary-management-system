using System.IO;using System.Text.Json;using System.Windows;using Columbary.Application;
namespace Columbary.Desktop;
internal static class CheckPrinter
{
 public static void Preview(CashVoucherEntry voucher,DateOnly paymentDate,Window owner){var profile=Load()??Default();var elements=profile.Elements?.Select(x=>x with{}).ToList()??[];Set(elements,"PartyValue",voucher.Payee.ToUpperInvariant());Set(elements,"DateValue",paymentDate.ToString("MMMM d, yyyy"));Set(elements,"AmountInWordsValue",MoneyInWords.PhilippinePesoWithFraction(voucher.NetAmount).ToUpperInvariant());Set(elements,"AmountValue",voucher.NetAmount.ToString("#,##0.00"));new DesignerPrintPreviewWindow(profile with{Elements=elements},$"Check - {voucher.Payee}"){Owner=owner}.ShowDialog();}
 private static PrintTemplateProfile? Load(){try{var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ColumbaryManagementSystem","print-templates.json");if(!File.Exists(path))return null;return (JsonSerializer.Deserialize<List<PrintTemplateProfile>>(File.ReadAllText(path))??[]).Where(x=>x.Published&&x.DocumentType=="Check").OrderByDescending(x=>x.ModifiedAt).FirstOrDefault();}catch{return null;}}
 private static PrintTemplateProfile Default()=>new("Standard Check","Check","Landscape",12,0,0,false,false,false,true,DateTimeOffset.Now,[new("DateValue","DATE",650,10,190,true,true,35,13),new("PartyValue","PAYEE",75,90,570,true,true,42,15,true),new("AmountInWordsValue","AMOUNT IN WORDS",75,170,650,true,true,55,13,true),new("AmountValue","0.00",700,255,170,true,true,38,14)]);
 private static void Set(List<DesignerElementProfile> items,string key,string value){var item=items.FirstOrDefault(x=>x.Key==key);if(item is not null)item.Text=value;}
}
