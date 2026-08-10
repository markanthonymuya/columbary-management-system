using System.IO;
using System.Text.Json;
using System.Windows;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class PettyCashVoucherDesignerPrinter
{
    public static bool Preview(PettyCashVoucherEntry voucher,OrganizationProfile organization,Window owner)
    {
        var source=Load();
        if(source is null)return false;
        var elements=source.Elements?.Select(x=>x with{}).ToList()??[];
        Set(elements,"Organization",organization.Name);Set(elements,"Address",organization.Address??"");Set(elements,"Phone",organization.PhoneNumber??"");
        Set(elements,"PrintTimestamp",$"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}");Set(elements,"Title","PETTY CASH VOUCHER");Set(elements,"DocumentNumberValue",voucher.DocumentNumber);
        Set(elements,"DateValue",voucher.Date.ToString("MMMM d, yyyy"));Set(elements,"PartyValue",voucher.Payee.ToUpperInvariant());Set(elements,"DescriptionValue",voucher.Particulars);
        var lines=voucher.ExpenseLines is {Count:>0}?voucher.ExpenseLines:[new CheckVoucherExpenseLine(voucher.AccountCode,voucher.AccountName,voucher.Particulars,voucher.Amount)];
        Set(elements,"LineItemsValue",string.Join("\n",lines.Select(x=>$"{x.AccountCode} - {x.AccountName} | {x.Description} | ₱{x.Amount:N2}")));
        Set(elements,"AmountValue",voucher.AmountDisplay);Set(elements,"AmountInWordsValue",MoneyInWords.PhilippinePeso(voucher.Amount).ToUpperInvariant());
        Set(elements,"StatusValue","MEMORANDUM ONLY — POST UPON CHECK VOUCHER REPLENISHMENT");Set(elements,"CurrentUserValue",voucher.RecordedBy.ToUpperInvariant());
        Set(elements,"Prepared",$"{voucher.RecordedBy.ToUpperInvariant()}\n________________\nPrepared by");Set(elements,"Received"," \n________________\nReceived by / Date");
        new DesignerPrintPreviewWindow(source with{Elements=elements},$"Petty Cash Voucher {voucher.DocumentNumber}"){Owner=owner}.ShowDialog();return true;
    }

    private static PrintTemplateProfile? Load()
    {
        try{var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ColumbaryManagementSystem","print-templates.json");if(!File.Exists(path))return null;return (JsonSerializer.Deserialize<List<PrintTemplateProfile>>(File.ReadAllText(path))??[]).Where(x=>x.Published&&x.DocumentType=="Petty Cash Voucher").OrderByDescending(x=>x.ModifiedAt).FirstOrDefault();}catch{return null;}
    }
    private static void Set(List<DesignerElementProfile> elements,string key,string value){var item=elements.FirstOrDefault(x=>x.Key==key);if(item is not null)item.Text=value;}
}
