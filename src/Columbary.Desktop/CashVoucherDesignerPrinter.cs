using System.IO;
using System.Text.Json;
using System.Windows;
using Columbary.Application;

namespace Columbary.Desktop;

internal static class CashVoucherDesignerPrinter
{
    public static bool Preview(CashVoucherEntry voucher,OrganizationProfile organization,Window owner)
    {
        var source=Load();
        if(source is null)return false;
        var elements=source.Elements?.Select(x=>x with{}).ToList()??[];
        Set(elements,"Organization",organization.Name);
        Set(elements,"Address",organization.Address??"");
        Set(elements,"Phone",organization.PhoneNumber??"");
        Set(elements,"PrintTimestamp",$"Printed: {DateTime.Now:MMM d, yyyy h:mm:ss tt}");
        Set(elements,"Title","CHECK VOUCHER");
        Set(elements,"DocumentNumberValue",voucher.DocumentNumber);
        Set(elements,"DateValue",voucher.Date.ToString("MMMM d, yyyy"));
        Set(elements,"PartyValue",voucher.Payee.ToUpperInvariant());
        Set(elements,"CheckNumberValue",voucher.CheckNumber??"—");
        Set(elements,"BankNameValue",voucher.BankAccount??"—");
        var itemization=voucher.ExpenseLines is {Count:>0}
            ?string.Join("\n",voucher.ExpenseLines.Select(x=>$"{x.AccountCode} - {x.AccountName} | {x.Description} | ₱{x.Amount:N2}"))
            :$"{voucher.AccountCode} - {voucher.AccountName}";
        Set(elements,"DescriptionValue",$"{itemization}\n{voucher.Particulars}");
        Set(elements,"AmountValue",voucher.NetAmountDisplay);
        Set(elements,"AmountInWordsValue",MoneyInWords.PhilippinePeso(voucher.NetAmount));
        Set(elements,"CurrentUserValue",voucher.RecordedBy.ToUpperInvariant());
        Set(elements,"Prepared",$"{voucher.RecordedBy.ToUpperInvariant()}\n________________\nPrepared by");
        Set(elements,"Checked",$"{organization.CheckedBy?.ToUpperInvariant()??""}\n________________\nChecked by");
        Set(elements,"Approved",$"{organization.ApprovedBy?.ToUpperInvariant()??""}\n________________\nApproved by");
        Set(elements,"Received"," \n________________\nReceived by / Date");
        new DesignerPrintPreviewWindow(source with{Elements=elements},$"Check Voucher {voucher.DocumentNumber}"){Owner=owner}.ShowDialog();
        return true;
    }

    private static PrintTemplateProfile? Load()
    {
        try
        {
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ColumbaryManagementSystem","print-templates.json");
            if(!File.Exists(path))return null;
            return (JsonSerializer.Deserialize<List<PrintTemplateProfile>>(File.ReadAllText(path))??[])
                .Where(x=>x.Published&&x.DocumentType is "Check Voucher" or "Cash / Check Voucher")
                .OrderByDescending(x=>x.ModifiedAt).FirstOrDefault();
        }
        catch{return null;}
    }

    private static void Set(List<DesignerElementProfile> elements,string key,string value)
    {
        var item=elements.FirstOrDefault(x=>x.Key==key);
        if(item is not null)item.Text=value;
    }
}
